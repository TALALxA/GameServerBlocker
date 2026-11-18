using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;

namespace GameServerBlocker.Infrastructure.Ipc;

/// <summary>
/// Client managing IPC communication with the elevated worker helper (GameServerBlocker.Elevated).
/// Launches the worker process on-demand with UAC elevation (Verb="runas").
/// </summary>
public sealed class ElevatedWorkerClient : IElevatedWorkerClient
{
    public const string PipeName = "GSB_Elevated_Pipe_V1";
    private readonly ILogger<ElevatedWorkerClient>? _logger;
    private readonly string? _customWorkerExePath;

    public ElevatedWorkerClient(string? customWorkerExePath = null, ILogger<ElevatedWorkerClient>? logger = null)
    {
        _customWorkerExePath = customWorkerExePath;
        _logger = logger;
    }

    public bool IsElevatedProcessAvailable => File.Exists(GetWorkerExecutablePath());

    public async Task<FirewallApplyResult> ExecuteFirewallTransactionAsync(
        BlockingProfile profile,
        IReadOnlyList<FirewallRuleSpec> newRules,
        string oldGenerationToRetainOrClean,
        CancellationToken cancellationToken = default)
    {
        // For IPC transaction, send profile, target program path, and address prefixes
        var programPath = newRules.FirstOrDefault()?.ProgramPath ?? string.Empty;
        var allPrefixes = newRules
            .SelectMany(r => r.RemoteAddresses)
            .Distinct()
            .ToList();

        var request = new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = profile,
            ProgramPath = programPath,
            Prefixes = allPrefixes
        };

        return await SendRequestAsync(request, cancellationToken);
    }

    public Task<FirewallApplyResult> ExecuteCleanupAsync(CancellationToken cancellationToken = default) =>
        ExecuteCleanupAsync(null, cancellationToken);

    public async Task<FirewallApplyResult> ExecuteCleanupAsync(string? programPath, CancellationToken cancellationToken = default)
    {
        var request = new IpcRequest
        {
            Command = "AllowAll",
            ProgramPath = programPath
        };

        return await SendRequestAsync(request, cancellationToken);
    }

    public async Task<FirewallApplyResult> ExecuteReconcileAsync(CancellationToken cancellationToken = default)
    {
        var request = new IpcRequest
        {
            Command = "Reconcile"
        };

        return await SendRequestAsync(request, cancellationToken);
    }

    /// <summary>
    /// Sends an IPC request to the elevated worker, launching it if necessary.
    /// </summary>
    private async Task<FirewallApplyResult> SendRequestAsync(IpcRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            // 1. Ensure worker process is spawned
            var spawnSuccess = EnsureWorkerRunning(out var spawnErrorResult);
            if (!spawnSuccess)
            {
                return spawnErrorResult!;
            }

            // 2. Connect to named pipe
            using var clientStream = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await clientStream.ConnectAsync(timeout: 15000, cancellationToken);

            using var reader = new StreamReader(clientStream, leaveOpen: true);
            using var writer = new StreamWriter(clientStream, leaveOpen: true) { AutoFlush = true };

            // 3. Send JSON request line
            var requestJson = JsonSerializer.Serialize(request);
            await writer.WriteLineAsync(requestJson.AsMemory(), cancellationToken);

            // 4. Read JSON response line
            var responseJson = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(responseJson))
            {
                return new FirewallApplyResult(
                    Success: false,
                    ActiveProfile: BlockingProfile.AllowAll,
                    RulesCreated: 0,
                    RulesDeleted: 0,
                    Message: "Elevated worker process closed without sending a response.");
            }

            var response = JsonSerializer.Deserialize<IpcResponse>(responseJson);
            return response?.ToApplyResult() ?? new FirewallApplyResult(
                Success: false,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Failed to deserialize worker response.");
        }
        catch (OperationCanceledException)
        {
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Firewall operation was cancelled.");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to communicate with permission helper.");
            return new FirewallApplyResult(
                Success: false,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Could not communicate with the Windows permission helper.",
                ErrorDetails: ex.Message);
        }
    }

    private bool EnsureWorkerRunning(out FirewallApplyResult? errorResult)
    {
        errorResult = null;
        var exePath = GetWorkerExecutablePath();

        if (!File.Exists(exePath))
        {
            _logger?.LogError("Permission helper was not found at {Path}", exePath);
            errorResult = new FirewallApplyResult(
                Success: false,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "The Windows permission helper could not be found.");
            return false;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = "--server",
            UseShellExecute = true,
            Verb = "runas" // Windows UAC prompt
        };

        try
        {
            _logger?.LogDebug("Starting permission helper...");
            using var process = Process.Start(startInfo);
            return true;
        }
        catch (Win32Exception win32Ex) when (win32Ex.NativeErrorCode == 1223) // ERROR_CANCELLED (User clicked 'No')
        {
            _logger?.LogInformation("Administrator permission was canceled. No changes were made.");
            errorResult = new FirewallApplyResult(
                Success: false,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Permission was not granted. No changes were made.",
                RequiresElevation: true);
            return false;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to start permission helper.");
            errorResult = new FirewallApplyResult(
                Success: false,
                ActiveProfile: BlockingProfile.AllowAll,
                RulesCreated: 0,
                RulesDeleted: 0,
                Message: "Failed to request administrator permissions.",
                ErrorDetails: ex.Message);
            return false;
        }
    }

    private string GetWorkerExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(_customWorkerExePath) && File.Exists(_customWorkerExePath))
            return _customWorkerExePath;

        var baseDir = AppContext.BaseDirectory;
        var canonicalPath = Path.Combine(baseDir, "GameServerBlocker.Elevated.exe");
        if (File.Exists(canonicalPath))
            return canonicalPath;

        // Fallbacks for local development build directories
        var devPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "GameServerBlocker.Elevated", "bin", "Debug", "net10.0-windows", "GameServerBlocker.Elevated.exe"));
        if (File.Exists(devPath))
            return devPath;

        var devReleasePath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "GameServerBlocker.Elevated", "bin", "Release", "net10.0-windows", "GameServerBlocker.Elevated.exe"));
        if (File.Exists(devReleasePath))
            return devReleasePath;

        return canonicalPath;
    }
}

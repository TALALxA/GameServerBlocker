using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure;
using GameServerBlocker.Infrastructure.Firewall;
using GameServerBlocker.Infrastructure.Ipc;

namespace GameServerBlocker.Elevated;

/// <summary>
/// Headless elevated console helper binary executing Windows Firewall operations requiring administrator privileges.
/// </summary>
public static class Program
{
    private static readonly HashSet<string> AllowedExecutableNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Overwatch.exe",
        "project8.exe",
        "deadlock.exe",
        "DeadByDaylight-Win64-Shipping.exe",
        "DeadByDaylight.exe"
    };

    public static async Task<int> Main(string[] args)
    {
        // 1. Verify elevation status
        if (!IsRunningAsAdministrator())
        {
            Console.Error.WriteLine("[GameServerBlocker-Elevated] Error: Process is not running with administrator privileges.");
            return 5; // ERROR_ACCESS_DENIED
        }

        // 2. Set up logging & DI
        var services = new ServiceCollection();
        services.AddGameServerBlockerInfrastructure();
        var serviceProvider = services.BuildServiceProvider();

        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("GameServerBlocker.Elevated");
        logger.LogInformation("Administrator helper started.");

        // 3. Command-line flags
        if (args.Length > 0 && args[0].Equals("--ping", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("PONG");
            return 0;
        }

        if (args.Length > 0 && args[0].Equals("--status", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("ELEVATED_READY");
            return 0;
        }

        if (args.Length > 0 && args[0].Equals("--clear-all", StringComparison.OrdinalIgnoreCase))
        {
            var adapter = serviceProvider.GetRequiredService<IFirewallPolicyAdapter>();
            var engine = new FirewallTransactionEngine(adapter, serviceProvider.GetService<ILogger<FirewallTransactionEngine>>());
            var result = engine.ClearAllRules();
            logger.LogInformation("All servers allowed.");
            Console.WriteLine($"CLEARED:{result.RulesDeleted}");
            return result.Success ? 0 : 1;
        }

        if (args.Length > 0 && args[0].Equals("--reconcile", StringComparison.OrdinalIgnoreCase))
        {
            var adapter = serviceProvider.GetRequiredService<IFirewallPolicyAdapter>();
            var engine = new FirewallTransactionEngine(adapter, serviceProvider.GetService<ILogger<FirewallTransactionEngine>>());
            engine.ReconcileStartupState();
            logger.LogInformation("Firewall rules verified.");
            Console.WriteLine("RECONCILED");
            return 0;
        }

        // 4. Run Named Pipe IPC Server with ACL allowing unelevated client access
        logger.LogDebug("Waiting for request...");

        try
        {
            var pipeSecurity = new PipeSecurity();

            // Allow Authenticated Users (standard unelevated desktop users) Read/Write access
            var authenticatedUsersSid = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                authenticatedUsersSid,
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow));

            // Allow Current User Read/Write access
            using (var identity = WindowsIdentity.GetCurrent())
            {
                if (identity.User != null)
                {
                    pipeSecurity.AddAccessRule(new PipeAccessRule(
                        identity.User,
                        PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance,
                        AccessControlType.Allow));
                }
            }

            // Allow Builtin Administrators Full Control
            var administratorsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                administratorsSid,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            using var serverStream = NamedPipeServerStreamAcl.Create(
                ElevatedWorkerClient.PipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                inBufferSize: 0,
                outBufferSize: 0,
                pipeSecurity);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await serverStream.WaitForConnectionAsync(cts.Token);

            using var reader = new StreamReader(serverStream);
            using var writer = new StreamWriter(serverStream) { AutoFlush = true };

            var requestLine = await reader.ReadLineAsync(cts.Token);
            if (string.IsNullOrWhiteSpace(requestLine))
            {
                logger.LogWarning("Received empty request.");
                return 1;
            }

            var request = JsonSerializer.Deserialize<IpcRequest>(requestLine);
            if (request == null)
            {
                logger.LogWarning("Received invalid request.");
                return 1;
            }

            logger.LogInformation("Applying server settings ({Profile})...", request.Profile);

            var adapter = serviceProvider.GetRequiredService<IFirewallPolicyAdapter>();
            var engine = new FirewallTransactionEngine(adapter, serviceProvider.GetService<ILogger<FirewallTransactionEngine>>());

            IpcResponse response;

            switch (request.Command.ToLowerInvariant())
            {
                case "ping":
                    response = new IpcResponse { Success = true, Message = "PONG" };
                    break;

                case "allowall":
                    if (!IsValidProgramPath(request.ProgramPath))
                    {
                        logger.LogWarning("Unauthorized game executable path: {Path}", request.ProgramPath);
                        response = new IpcResponse { Success = false, Message = "Unauthorized game executable path." };
                        break;
                    }

                    var allowResult = engine.ClearRulesForProgram(request.ProgramPath);
                    response = new IpcResponse
                    {
                        Success = allowResult.Success,
                        Message = allowResult.Message,
                        ActiveProfile = allowResult.ActiveProfile,
                        RulesCreated = allowResult.RulesCreated,
                        RulesDeleted = allowResult.RulesDeleted,
                        ErrorDetails = allowResult.ErrorDetails
                    };
                    break;

                case "reconcile":
                    engine.ReconcileStartupState();
                    response = new IpcResponse { Success = true, Message = "Startup state reconciled." };
                    break;

                case "applyprofile":
                    if (!IsValidProgramPath(request.ProgramPath))
                    {
                        logger.LogWarning("Unauthorized game executable path: {Path}", request.ProgramPath);
                        response = new IpcResponse { Success = false, Message = "Unauthorized game executable path." };
                        break;
                    }

                    var targetPrefixes = new List<CloudPrefix>();
                    foreach (var p in request.Prefixes)
                    {
                        if (IPNetwork.TryParse(p, out var net))
                        {
                            bool isV6 = net.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
                            targetPrefixes.Add(new CloudPrefix(net, string.Empty, "Google Cloud", isV6));
                        }
                    }

                    var applyResult = engine.ApplyProfile(request.Profile, targetPrefixes, request.ProgramPath ?? string.Empty);
                    response = new IpcResponse
                    {
                        Success = applyResult.Success,
                        Message = applyResult.Message,
                        ActiveProfile = applyResult.ActiveProfile,
                        RulesCreated = applyResult.RulesCreated,
                        RulesDeleted = applyResult.RulesDeleted,
                        ErrorDetails = applyResult.ErrorDetails
                    };
                    break;

                default:
                    response = new IpcResponse { Success = false, Message = $"Unknown command '{request.Command}'" };
                    break;
            }

            var responseJson = JsonSerializer.Serialize(response);
            await writer.WriteLineAsync(responseJson.AsMemory(), cts.Token);
            logger.LogInformation(response.Success ? "Server settings applied successfully." : "Failed to apply server settings.");

            return response.Success ? 0 : 1;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Connection timed out waiting for application.");
            return 2;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to apply server settings.");
            return 1;
        }
    }

    private static bool IsValidProgramPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        try
        {
            var cleanPath = path.Trim().Trim('\"');
            var fileName = Path.GetFileName(cleanPath);
            return AllowedExecutableNames.Contains(fileName);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}

using System.IO.Pipes;
using System.Text.Json;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Ipc;
using Xunit;

namespace GameServerBlocker.Core.Tests.Ipc;

public class NamedPipeIpcTests
{
    [Fact]
    public async Task NamedPipeCommunication_SendRequestAndReceiveResponse_WorksSeamlessly()
    {
        var testPipeName = "GSB_Test_Pipe_" + Guid.NewGuid().ToString("N");

        // 1. Start test named pipe server
        var serverTask = Task.Run(async () =>
        {
            using var server = new NamedPipeServerStream(testPipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync();

            using var reader = new StreamReader(server);
            using var writer = new StreamWriter(server) { AutoFlush = true };

            var line = await reader.ReadLineAsync();
            var req = JsonSerializer.Deserialize<IpcRequest>(line!);

            var resp = new IpcResponse
            {
                Success = true,
                Message = $"Processed command {req?.Command}",
                ActiveProfile = req?.Profile ?? BlockingProfile.AllowAll,
                RulesCreated = 2,
                RulesDeleted = 0
            };

            await writer.WriteLineAsync(JsonSerializer.Serialize(resp));
        });

        // 2. Connect client and send request
        using var client = new NamedPipeClientStream(".", testPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(timeout: 5000);

        using var clientReader = new StreamReader(client);
        using var clientWriter = new StreamWriter(client) { AutoFlush = true };

        var request = new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = "Overwatch.exe",
            Prefixes = new[] { "34.166.0.0/16" }
        };

        await clientWriter.WriteLineAsync(JsonSerializer.Serialize(request));
        var responseLine = await clientReader.ReadLineAsync();

        await serverTask;

        Assert.NotNull(responseLine);
        var response = JsonSerializer.Deserialize<IpcResponse>(responseLine);
        Assert.NotNull(response);
        Assert.True(response.Success);
        Assert.Equal(BlockingProfile.MiddleEast, response.ActiveProfile);
        Assert.Equal("Processed command ApplyProfile", response.Message);
        Assert.Equal(2, response.RulesCreated);
    }

    [Fact]
    public async Task NamedPipeServerStreamAcl_WithUnelevatedClientAcl_AllowsConnectionAndCommunication()
    {
        var testPipeName = "GSB_Acl_Test_Pipe_" + Guid.NewGuid().ToString("N");

        var pipeSecurity = new PipeSecurity();
        var authenticatedUsersSid = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null);
        pipeSecurity.AddAccessRule(new PipeAccessRule(
            authenticatedUsersSid,
            PipeAccessRights.ReadWrite,
            System.Security.AccessControl.AccessControlType.Allow));

        using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            if (identity.User != null)
            {
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    identity.User,
                    PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance,
                    System.Security.AccessControl.AccessControlType.Allow));
            }
        }

        var serverTask = Task.Run(async () =>
        {
            using var server = NamedPipeServerStreamAcl.Create(
                testPipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                inBufferSize: 0,
                outBufferSize: 0,
                pipeSecurity);

            await server.WaitForConnectionAsync();

            using var reader = new StreamReader(server);
            using var writer = new StreamWriter(server) { AutoFlush = true };

            var line = await reader.ReadLineAsync();
            var req = JsonSerializer.Deserialize<IpcRequest>(line!);

            var resp = new IpcResponse
            {
                Success = true,
                Message = $"ACL OK: {req?.Command}",
                ActiveProfile = req?.Profile ?? BlockingProfile.AllowAll
            };

            await writer.WriteLineAsync(JsonSerializer.Serialize(resp));
        });

        using var client = new NamedPipeClientStream(".", testPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(timeout: 5000);

        using var clientReader = new StreamReader(client);
        using var clientWriter = new StreamWriter(client) { AutoFlush = true };

        var request = new IpcRequest { Command = "Ping" };
        await clientWriter.WriteLineAsync(JsonSerializer.Serialize(request));

        var responseLine = await clientReader.ReadLineAsync();
        await serverTask;

        Assert.NotNull(responseLine);
        var response = JsonSerializer.Deserialize<IpcResponse>(responseLine);
        Assert.NotNull(response);
        Assert.True(response.Success);
        Assert.Equal("ACL OK: Ping", response.Message);
    }
}

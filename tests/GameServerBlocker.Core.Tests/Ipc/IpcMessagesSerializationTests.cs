using System.Text.Json;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Ipc;
using Xunit;

namespace GameServerBlocker.Core.Tests.Ipc;

public class IpcMessagesSerializationTests
{
    [Fact]
    public void IpcRequest_SerializationRoundTrip_PreservesAllFields()
    {
        var request = new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = @"C:\Games\Overwatch\_retail_\Overwatch.exe",
            Prefixes = new[] { "34.166.0.0/16", "34.166.32.0/20" }
        };

        var json = JsonSerializer.Serialize(request);
        var deserialized = JsonSerializer.Deserialize<IpcRequest>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(request.Command, deserialized.Command);
        Assert.Equal(request.Profile, deserialized.Profile);
        Assert.Equal(request.ProgramPath, deserialized.ProgramPath);
        Assert.Equal(request.Prefixes, deserialized.Prefixes);
    }

    [Fact]
    public void IpcResponse_SerializationRoundTrip_PreservesAllFields()
    {
        var response = new IpcResponse
        {
            Success = true,
            Message = "Settings updated successfully.",
            ActiveProfile = BlockingProfile.OutsideEurope,
            RulesCreated = 8,
            RulesDeleted = 4,
            RequiresElevation = false,
            ErrorDetails = null
        };

        var json = JsonSerializer.Serialize(response);
        var deserialized = JsonSerializer.Deserialize<IpcResponse>(json);

        Assert.NotNull(deserialized);
        Assert.True(deserialized.Success);
        Assert.Equal(response.Message, deserialized.Message);
        Assert.Equal(response.ActiveProfile, deserialized.ActiveProfile);
        Assert.Equal(response.RulesCreated, deserialized.RulesCreated);
        Assert.Equal(response.RulesDeleted, deserialized.RulesDeleted);

        var applyResult = deserialized.ToApplyResult();
        Assert.True(applyResult.Success);
        Assert.Equal(BlockingProfile.OutsideEurope, applyResult.ActiveProfile);
        Assert.Equal(8, applyResult.RulesCreated);
        Assert.Equal(4, applyResult.RulesDeleted);
    }
}

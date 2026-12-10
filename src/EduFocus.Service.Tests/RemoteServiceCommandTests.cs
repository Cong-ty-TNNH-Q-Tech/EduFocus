using EduFocus.Ports.DTOs;
using EduFocus.Ports.Protection;
using EduFocus.Ports.Security;
using EduFocus.Ports.ServiceControl;
using EduFocus.Service.Control;
using EduFocus.Service.Runtime;
using EduFocus.Service.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.Service.Tests;

public sealed class RemoteServiceCommandTests
{
    private readonly RecordingProtectionUseCase _protection = new();
    private readonly ServiceRequestAuthorizer _authorizer = new();
    private readonly ServiceRuntimeStatus _status = new();
    private readonly ServiceCommandHandler _handler;

    public RemoteServiceCommandTests()
    {
        _protection.Observer = _authorizer;
        _status.MarkStarted(DateTimeOffset.UtcNow);
        _handler = new ServiceCommandHandler(
            _protection,
            _authorizer,
            _status,
            TimeProvider.System);
    }

    [Theory]
    [InlineData(ServiceControlCommand.RemoteEnable)]
    [InlineData(ServiceControlCommand.RemoteDisable)]
    public async Task Remote_commands_require_non_empty_command_and_device_ids(string command)
    {
        var missingBoth = await _handler.HandleAsync(
            new ServiceControlRequest(ServiceControlProtocol.Version, command));
        missingBoth.Ok.Should().BeFalse();
        missingBoth.ErrorCode.Should().Be(ServiceControlErrorCode.Unauthorized);

        var emptyCommandId = await _handler.HandleAsync(
            new ServiceControlRequest(
                ServiceControlProtocol.Version,
                command,
                Guid.Empty,
                Guid.NewGuid()));
        emptyCommandId.Ok.Should().BeFalse();
        emptyCommandId.ErrorCode.Should().Be(ServiceControlErrorCode.Unauthorized);

        var emptyDeviceId = await _handler.HandleAsync(
            new ServiceControlRequest(
                ServiceControlProtocol.Version,
                command,
                Guid.NewGuid(),
                Guid.Empty));
        emptyDeviceId.Ok.Should().BeFalse();
        emptyDeviceId.ErrorCode.Should().Be(ServiceControlErrorCode.Unauthorized);

        _protection.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task Remote_enable_and_disable_open_scoped_remote_context_and_restore_on_exit()
    {
        var cmdId = Guid.NewGuid();
        var reqDevId = Guid.NewGuid();

        var enableRes = await _handler.HandleAsync(
            new ServiceControlRequest(
                ServiceControlProtocol.Version,
                ServiceControlCommand.RemoteEnable,
                cmdId,
                reqDevId));

        enableRes.Ok.Should().BeTrue();
        _authorizer.IsAuthenticated.Should().BeFalse();
        _authorizer.CurrentRemoteCommand.Should().BeNull();
        _protection.Commands.Should().ContainSingle(c =>
            c.Command == ServiceControlCommand.Enable && c.Authorized);

        var disableRes = await _handler.HandleAsync(
            new ServiceControlRequest(
                ServiceControlProtocol.Version,
                ServiceControlCommand.RemoteDisable,
                Guid.NewGuid(),
                reqDevId));

        disableRes.Ok.Should().BeTrue();
        _authorizer.IsAuthenticated.Should().BeFalse();
        _authorizer.CurrentRemoteCommand.Should().BeNull();
        _protection.Commands.Should().HaveCount(2);
    }
}

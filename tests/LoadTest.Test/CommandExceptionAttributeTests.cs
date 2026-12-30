namespace LoadTest.Test;

using Cocona;
using Cocona.Command;
using Cocona.CommandLine;
using LoadTest.Helpers;
using System.Runtime.CompilerServices;

public class CommandExceptionAttributeTests
{
    private static ValueTask<int> RunAsync(Func<ValueTask<int>> command)
    {
        // The context requires a descriptor, but the filter doesn't use it.
        var descriptor = (CommandDescriptor)RuntimeHelpers.GetUninitializedObject(typeof(CommandDescriptor));

        return new CommandExceptionAttribute().OnCommandExecutionAsync(new(descriptor, ParsedCommandLine.Empty, new object()), _ => command());
    }

    [Fact]
    public async Task Cancelled_command_exits_with_1()
    {
        Assert.Equal(1, await RunAsync(() => throw new OperationCanceledException()));
    }

    [Fact]
    public async Task Failed_command_exits_with_1()
    {
        Assert.Equal(1, await RunAsync(() => throw new InvalidOperationException("Failed.")));
    }

    [Fact]
    public async Task Cocona_exceptions_are_left_to_cocona()
    {
        await Assert.ThrowsAsync<CommandExitedException>(async () => await RunAsync(() => throw new CommandExitedException(3)));
    }

    [Fact]
    public async Task Completed_command_keeps_its_exit_code()
    {
        Assert.Equal(3, await RunAsync(() => ValueTask.FromResult(3)));
    }
}

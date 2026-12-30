namespace LoadTest.Test;

using LoadTest.Helpers;

public class CommandCancellationAttributeTests
{
    [Fact]
    public async Task Cancelled_command_exits_with_1()
    {
        Assert.Equal(1, await new CommandCancellationAttribute().OnCommandExecutionAsync(null, _ => throw new OperationCanceledException()));
    }

    [Fact]
    public async Task Completed_command_keeps_its_exit_code()
    {
        Assert.Equal(3, await new CommandCancellationAttribute().OnCommandExecutionAsync(null, _ => ValueTask.FromResult(3)));
    }
}

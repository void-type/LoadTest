namespace LoadTest.Test;

using Cocona;
using Cocona.Command;
using Cocona.CommandLine;
using LoadTest.Helpers;
using System.Runtime.CompilerServices;

public class CommandExceptionAttributeTests
{
    private static ValueTask<int> RunAsync(Func<ValueTask<int>> command, params CommandOption[] options)
    {
        // The context requires a descriptor, but the filter doesn't use it.
        var descriptor = (CommandDescriptor)RuntimeHelpers.GetUninitializedObject(typeof(CommandDescriptor));

        return new CommandExceptionAttribute().OnCommandExecutionAsync(new(descriptor, new ParsedCommandLine(options, [], []), new object()), _ => command());
    }

    [Fact]
    public async Task Cancelled_command_exits_with_1()
    {
        Assert.Equal(1, await RunAsync(() => throw new OperationCanceledException()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_command_exits_with_1_and_only_shows_the_stack_trace_when_verbose(bool isVerbose)
    {
        var verbose = new CommandOptionDescriptor(typeof(bool), "verbose", ['v'], "", CoconaDefaultValue.None, null, CommandOptionFlags.None, []);
        CommandOption[] options = isVerbose ? [new(verbose, "true", 0)] : [];
        var originalError = Console.Error;
        using var error = new StringWriter();
        Console.SetError(error);

        try
        {
            Assert.Equal(1, await RunAsync(() => throw new InvalidOperationException("Failed."), options));
        }
        finally
        {
            Console.SetError(originalError);
        }

        Assert.Contains("Failed.", error.ToString());
        Assert.Equal(isVerbose, error.ToString().Contains("   at "));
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

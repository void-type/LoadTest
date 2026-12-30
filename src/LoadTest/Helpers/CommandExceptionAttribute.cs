using Cocona;
using Cocona.Command.Binder;
using Cocona.Filters;

namespace LoadTest.Helpers;

/// <summary>
/// Logs exceptions as a single line, or with the stack trace when the command is verbose.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class CommandExceptionAttribute : CommandFilterAttribute
{
    public override async ValueTask<int> OnCommandExecutionAsync(CoconaCommandExecutingContext ctx, CommandExecutionDelegate next)
    {
        try
        {
            return await next(ctx);
        }
        catch (OperationCanceledException)
        {
            // Cancelled before the command can show results, such as while loading the sitemap.
            Console.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex) when (ex is not (CommandExitedException or ParameterBinderException))
        {
            // Cocona handles its own exceptions.
            var isVerbose = ctx.ParsedCommandLine.Options.Any(x => x.Option.Name == "verbose");

            await Console.Error.WriteLineAsync(isVerbose ? ex.ToString() : $"Error: {ex.Message} Use --verbose for details.");
            return 1;
        }
    }
}

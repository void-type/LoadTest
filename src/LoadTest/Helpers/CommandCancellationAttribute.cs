using Cocona.Filters;

namespace LoadTest.Helpers;

/// <summary>
/// Exits cleanly when a command is cancelled before it can show results, such as while loading the sitemap.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class CommandCancellationAttribute : CommandFilterAttribute
{
    public override async ValueTask<int> OnCommandExecutionAsync(CoconaCommandExecutingContext ctx, CommandExecutionDelegate next)
    {
        try
        {
            return await next(ctx);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Cancelled.");
            return 1;
        }
    }
}

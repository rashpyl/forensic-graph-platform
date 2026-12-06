using ForensicGraph.Api.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ForensicGraph.Tests.Api;

public class GlobalExceptionHandlerTests
{
    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation)]
    [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
    public async Task Concurrent_write_violation_becomes_409_with_retry_message(string sqlState)
    {
        var (status, problem) = await HandleAsync(SaveFailure(sqlState));

        Assert.Equal(StatusCodes.Status409Conflict, status);
        Assert.Equal(GlobalExceptionHandler.ConcurrentWriteMessage, problem.Detail);
    }

    [Fact]
    public async Task Other_database_errors_stay_500()
    {
        var (status, problem) = await HandleAsync(SaveFailure(PostgresErrorCodes.CheckViolation));

        Assert.Equal(StatusCodes.Status500InternalServerError, status);
        Assert.Null(problem.Detail);
    }

    private static DbUpdateException SaveFailure(string sqlState) =>
        new("Saving failed.", new PostgresException("violation", "ERROR", "ERROR", sqlState));

    private static async Task<(int Status, ProblemDetails Problem)> HandleAsync(Exception exception)
    {
        var problems = new CapturingProblemDetailsService();
        var handler = new GlobalExceptionHandler(
            problems, new ProductionEnvironment(), NullLogger<GlobalExceptionHandler>.Instance);
        var context = new DefaultHttpContext();

        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        return (context.Response.StatusCode, problems.Last!);
    }

    private sealed class CapturingProblemDetailsService : IProblemDetailsService
    {
        public ProblemDetails? Last { get; private set; }

        public ValueTask WriteAsync(ProblemDetailsContext context)
        {
            Last = context.ProblemDetails;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "ForensicGraph.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

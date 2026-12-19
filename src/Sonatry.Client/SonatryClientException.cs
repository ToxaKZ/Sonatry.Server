using Sonatry.Api;

namespace Sonatry.Client;

public sealed class SonatryClientException(int statusCode, ApiProblem problem) : Exception(problem.Message)
{
    public int StatusCode { get; } = statusCode;
    public ApiProblem Problem { get; } = problem;
}

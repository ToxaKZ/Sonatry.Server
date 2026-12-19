using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Sonatry.Api;
using Sonatry.Core;

namespace Sonatry.Server;

public static class SessionEvents
{
    public static async Task WriteAsync(HttpContext context, CallSession session, long after)
    {
        var publicLifetime = context.Items[RequestSecurity.PublicHttpLifetimeKey] is CancellationToken token
            ? token : CancellationToken.None;
        using var linked = publicLifetime.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, publicLifetime)
            : null;
        var cancellation = linked?.Token ?? context.RequestAborted;
        await using var subscription = session.Subscribe(256, after);
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers["X-Accel-Buffering"] = "no";
        try
        {
            await context.Response.StartAsync(cancellation);
            await foreach (var item in subscription.ReadAllAsync(cancellation))
            {
                using var writeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                writeTimeout.CancelAfter(TimeSpan.FromSeconds(10));
                var json = JsonSerializer.Serialize(item, ApiJson.Options);
                await context.Response.WriteAsync($"id: {item.Sequence}\nevent: {item.Type}\ndata: {json}\n\n", writeTimeout.Token);
                await context.Response.Body.FlushAsync(writeTimeout.Token);
            }
        }
        catch (SonatryException error) when (error.Code == "subscriber_lag")
        {
            var problem = new ApiProblem("subscriber_lag", "Read the session snapshot and resume from its last sequence.", context.TraceIdentifier, true);
            await context.Response.WriteAsync("event: snapshot-required\ndata: " + JsonSerializer.Serialize(problem, ApiJson.Options) + "\n\n", cancellation);
        }
        catch (OperationCanceledException)
        {
            if (!publicLifetime.IsCancellationRequested) context.Abort();
        }
    }
}

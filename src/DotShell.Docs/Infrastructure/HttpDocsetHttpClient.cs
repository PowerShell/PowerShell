// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Net.Http;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;

namespace DotShell.Docs.Infrastructure;

public sealed class HttpDocsetHttpClient : IDocsetHttpClient
{
    public const string UserAgent = "DotShell-DocsScraper/1.0";

    private static readonly HttpClient Client = CreateClient();

    public HttpFetchResult Get(Uri uri)
    {
        using HttpResponseMessage response = Client.GetAsync(uri).GetAwaiter().GetResult();
        byte[] body = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        return new HttpFetchResult
        {
            Uri = response.RequestMessage?.RequestUri ?? uri,
            StatusCode = (int)response.StatusCode,
            ContentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty,
            Body = body,
        };
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }
}

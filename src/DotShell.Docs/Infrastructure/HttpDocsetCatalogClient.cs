// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Net.Http;
using DotShell.Docs.Abstractions;

namespace DotShell.Docs.Infrastructure;

public sealed class HttpDocsetCatalogClient : IDocsetCatalogClient
{
    private static readonly HttpClient Client = CreateClient();

    public string DownloadString(Uri uri)
    {
        using HttpResponseMessage response = Client.GetAsync(uri).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
    }

    public void DownloadFile(Uri uri, string destinationPath)
    {
        using HttpResponseMessage response = Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using Stream input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
        using FileStream output = File.Create(destinationPath);
        input.CopyTo(output);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DotShell.Docs/1.0");
        return client;
    }
}

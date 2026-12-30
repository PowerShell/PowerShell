// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Net.Http;
using System.Text;
using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;

namespace DotShell.Archive.Web.Crawl;

public sealed class HttpArchiveClient : IArchiveHttpClient, IDisposable
{
    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    public HttpArchiveClient()
        : this(new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }), ownsClient: true)
    {
    }

    public HttpArchiveClient(HttpClient client, bool ownsClient = false)
    {
        _client = client;
        _ownsClient = ownsClient;
    }

    public ArchiveHttpResponse Send(ArchiveHttpRequest request)
    {
        using var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);
        message.Headers.TryAddWithoutValidation("User-Agent", request.UserAgent);
        if (request.Headers is not null)
        {
            foreach (KeyValuePair<string, string> header in request.Headers)
            {
                message.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        using HttpResponseMessage response = _client.Send(message);
        byte[] body = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Headers)
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Content.Headers)
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        Uri finalUri = response.RequestMessage?.RequestUri ?? request.Url;
        byte[] rawRequest = BuildRawRequest(request, finalUri);
        byte[] rawResponse = BuildRawResponse(response, headers, body);
        return new ArchiveHttpResponse
        {
            Url = finalUri,
            StatusCode = (int)response.StatusCode,
            ReasonPhrase = response.ReasonPhrase ?? string.Empty,
            Headers = headers,
            Body = body,
            RawRequest = rawRequest,
            RawResponse = rawResponse,
        };
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }

    public static byte[] BuildRawRequest(ArchiveHttpRequest request, Uri uri)
    {
        var builder = new StringBuilder();
        builder.Append(request.Method).Append(' ').Append(uri.PathAndQuery).Append(" HTTP/1.1\r\n");
        builder.Append("Host: ").Append(uri.Authority).Append("\r\n");
        builder.Append("User-Agent: ").Append(request.UserAgent).Append("\r\n");
        builder.Append("\r\n");
        return Encoding.ASCII.GetBytes(builder.ToString());
    }

    internal static byte[] BuildRawResponse(HttpResponseMessage response, IReadOnlyDictionary<string, string> headers, byte[] body)
    {
        var builder = new StringBuilder();
        builder.Append("HTTP/1.1 ").Append((int)response.StatusCode).Append(' ').Append(response.ReasonPhrase).Append("\r\n");
        foreach (KeyValuePair<string, string> header in headers)
        {
            builder.Append(header.Key).Append(": ").Append(header.Value).Append("\r\n");
        }

        builder.Append("\r\n");
        byte[] headerBytes = Encoding.ASCII.GetBytes(builder.ToString());
        var raw = new byte[headerBytes.Length + body.Length];
        Buffer.BlockCopy(headerBytes, 0, raw, 0, headerBytes.Length);
        Buffer.BlockCopy(body, 0, raw, headerBytes.Length, body.Length);
        return raw;
    }

    public static byte[] BuildRawResponse(int status, string reason, IReadOnlyDictionary<string, string> headers, byte[] body)
    {
        var builder = new StringBuilder();
        builder.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
        foreach (KeyValuePair<string, string> header in headers)
        {
            builder.Append(header.Key).Append(": ").Append(header.Value).Append("\r\n");
        }

        builder.Append("\r\n");
        byte[] headerBytes = Encoding.ASCII.GetBytes(builder.ToString());
        var raw = new byte[headerBytes.Length + body.Length];
        Buffer.BlockCopy(headerBytes, 0, raw, 0, headerBytes.Length);
        Buffer.BlockCopy(body, 0, raw, headerBytes.Length, body.Length);
        return raw;
    }
}

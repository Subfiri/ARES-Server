using System.Text;
using System.Text.Json.Serialization;
using Ares.Host.Services.Routing;

namespace Ares.Host.Tests;

public sealed class BackendRequestTests
{
    private sealed record SampleBody([property: JsonPropertyName("name")] string? Name, [property: JsonPropertyName("count")] int? Count);

    [Fact]
    public void Parses_valid_json_object_and_preserves_metadata()
    {
        byte[] body = [.. """{"name":"alpha","count":3}"""u8];
        BackendRequest request = new("POST", "/test", "Bearer tok", body, null);

        Assert.Equal("POST", request.Method);
        Assert.Equal("/test", request.Path);
        Assert.Equal("Bearer tok", request.Authorization);
        Assert.NotNull(request.Json);

        SampleBody parsed = request.Read<SampleBody>();
        Assert.Equal("alpha", parsed.Name);
        Assert.Equal(3, parsed.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"hello\"")]
    [InlineData("null")]
    public void Non_object_or_invalid_body_sets_json_null_and_reads_as_empty_object(string raw)
    {
        BackendRequest request = new("POST", "/test", null, Encoding.UTF8.GetBytes(raw), null);

        Assert.Null(request.Json);
        Assert.Equal(new SampleBody(null, null), request.Read<SampleBody>());
    }

    [Fact]
    public void Read_returns_empty_object_when_json_field_has_wrong_type()
    {
        byte[] body = [.. """{"name":"alpha","count":"not-a-number"}"""u8];
        BackendRequest request = new("POST", "/test", null, body, null);

        Assert.NotNull(request.Json);
        Assert.Equal(new SampleBody(null, null), request.Read<SampleBody>());
    }

    [Fact]
    public void FormValue_returns_matching_field_or_null()
    {
        Dictionary<string, string> form = new() { ["grant_type"] = "client_credentials" };
        BackendRequest withForm = new("POST", "/token", null, [], form);
        BackendRequest withoutForm = new("POST", "/token", null, [], null);

        Assert.Equal("client_credentials", withForm.FormValue("grant_type"));
        Assert.Null(withForm.FormValue("missing"));
        Assert.Null(withoutForm.FormValue("grant_type"));
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ares.Host.Tests;

public sealed class JsonKeyShapeTests
{
    [Theory]
    [InlineData("\"hello\"", "string")]
    [InlineData("42", "number")]
    [InlineData("3.14", "number")]
    [InlineData("true", "boolean")]
    [InlineData("false", "boolean")]
    [InlineData("null", "null")]
    public void Primitives_map_to_their_type_names(string json, string expected)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonNode shape = JsonKeyShape.Of(doc.RootElement);
        Assert.Equal(expected, shape.GetValue<string>());
    }

    [Fact]
    public void Empty_object_and_empty_array_preserve_empty_containers()
    {
        using JsonDocument objDoc = JsonDocument.Parse("{}");
        Assert.Equal("{}", JsonKeyShape.Of(objDoc.RootElement).ToJsonString());

        using JsonDocument arrDoc = JsonDocument.Parse("[]");
        Assert.Equal("[]", JsonKeyShape.Of(arrDoc.RootElement).ToJsonString());
    }

    [Fact]
    public void Object_keys_are_sorted_ordinally_and_values_are_replaced_by_shapes()
    {
        using JsonDocument doc = JsonDocument.Parse("""
            {"z": 1, "B": true, "a": {"second": null, "first": "x"}}
            """);

        JsonNode shape = JsonKeyShape.Of(doc.RootElement);
        Assert.Equal("""{"B":"boolean","a":{"first":"string","second":"null"},"z":"number"}""", shape.ToJsonString());
    }

    [Fact]
    public void Array_of_primitives_uses_first_element_shape()
    {
        using JsonDocument doc = JsonDocument.Parse("""["first", 2, true]""");
        Assert.Equal("""["string"]""", JsonKeyShape.Of(doc.RootElement).ToJsonString());
    }

    [Fact]
    public void Array_of_objects_merges_distinct_keys_and_keeps_first_seen_shape()
    {
        using JsonDocument doc = JsonDocument.Parse("""
            [
              {"b": 1, "a": "x"},
              {"c": true, "a": 999},
              {"d": {"k": "v"}}
            ]
            """);

        Assert.Equal("""[{"a":"string","b":"number","c":"boolean","d":{"k":"string"}}]""", JsonKeyShape.Of(doc.RootElement).ToJsonString());
    }

    [Fact]
    public void Array_mixing_objects_and_primitives_keeps_merged_object_shape()
    {
        using JsonDocument doc = JsonDocument.Parse("""[{"a": 1}, "ignored", {"b": false}]""");
        Assert.Equal("""[{"a":"number","b":"boolean"}]""", JsonKeyShape.Of(doc.RootElement).ToJsonString());
    }
}

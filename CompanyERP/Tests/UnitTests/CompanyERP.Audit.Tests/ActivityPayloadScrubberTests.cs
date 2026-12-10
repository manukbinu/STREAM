using System.Text.Json;
using CompanyERP.Audit.Application.Ingestion;

namespace CompanyERP.Audit.Tests;

public sealed class ActivityPayloadScrubberTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static JsonElement Scrubbed(string text) => Json(ActivityPayloadScrubber.Scrub(Json(text))!);

    [Fact]
    public void Nothing_in_means_nothing_stored()
    {
        ActivityPayloadScrubber.Scrub(null).ShouldBeNull();
        ActivityPayloadScrubber.Scrub(Json("null")).ShouldBeNull();
    }

    [Theory]
    [InlineData("password")]
    [InlineData("Password")]
    [InlineData("passwordHash")]
    [InlineData("newPassword")]
    [InlineData("refreshToken")]
    [InlineData("accessToken")]
    [InlineData("api_key")]
    [InlineData("apiKey")]
    [InlineData("X-Api-Key")]
    [InlineData("secret")]
    [InlineData("clientSecret")]
    [InlineData("authorization")]
    [InlineData("cookie")]
    [InlineData("connectionString")]
    [InlineData("privateKey")]
    [InlineData("credentials")]
    public void Values_under_secret_looking_keys_are_replaced(string key)
    {
        var result = Scrubbed($$"""{ "{{key}}": "hunter2", "title": "kept" }""");

        result.GetProperty(key).GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
        result.GetProperty("title").GetString().ShouldBe("kept");
    }

    [Fact]
    public void Secrets_are_found_at_any_depth_including_inside_arrays()
    {
        var result = Scrubbed("""
            { "user": { "name": "ada", "login": { "Password": "x", "history": [ { "token": "t", "ok": 1 }, { "note": "fine" } ] } } }
            """);

        var login = result.GetProperty("user").GetProperty("login");
        login.GetProperty("Password").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
        login.GetProperty("history")[0].GetProperty("token").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
        login.GetProperty("history")[0].GetProperty("ok").GetInt32().ShouldBe(1);
        login.GetProperty("history")[1].GetProperty("note").GetString().ShouldBe("fine");
        result.GetProperty("user").GetProperty("name").GetString().ShouldBe("ada");
    }

    [Fact]
    public void Redaction_covers_values_of_any_type_not_just_strings()
    {
        var result = Scrubbed("""{ "secret": { "inner": 1 }, "token": 12345, "apiKey": [1, 2] }""");

        result.GetProperty("secret").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
        result.GetProperty("token").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
        result.GetProperty("apiKey").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
    }

    [Fact]
    public void A_flag_or_an_empty_value_under_a_secret_looking_key_holds_no_secret_and_is_kept()
    {
        var result = Scrubbed("""{ "mustChangePassword": true, "hasPassword": false, "refreshToken": null, "passwordHash": "x", "token": 0 }""");

        result.GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        result.GetProperty("hasPassword").GetBoolean().ShouldBeFalse();
        result.GetProperty("refreshToken").ValueKind.ShouldBe(JsonValueKind.Null);
        result.GetProperty("passwordHash").GetString().ShouldBe(ActivityPayloadScrubber.Redacted, "text is still redacted");
        result.GetProperty("token").GetString().ShouldBe(ActivityPayloadScrubber.Redacted, "so is a number: a numeric token is a token");
    }

    [Fact]
    public void A_flag_is_kept_at_any_depth_but_an_object_or_a_list_under_the_same_key_is_not()
    {
        var result = Scrubbed("""{ "user": { "mustChangePassword": true, "password": { "inner": true }, "secrets": [true] } }""");

        result.GetProperty("user").GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        result.GetProperty("user").GetProperty("password").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
        result.GetProperty("user").GetProperty("secrets").GetString().ShouldBe(ActivityPayloadScrubber.Redacted);
    }

    [Fact]
    public void Ordinary_values_of_every_type_pass_through_unchanged()
    {
        var result = Scrubbed("""{ "name": "Acme", "count": 3, "active": true, "ratio": 1.5, "missing": null, "tags": ["a", "b"] }""");

        result.GetProperty("name").GetString().ShouldBe("Acme");
        result.GetProperty("count").GetInt32().ShouldBe(3);
        result.GetProperty("active").GetBoolean().ShouldBeTrue();
        result.GetProperty("ratio").GetDouble().ShouldBe(1.5);
        result.GetProperty("missing").ValueKind.ShouldBe(JsonValueKind.Null);
        result.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString()).ShouldBe(["a", "b"]);
    }

    [Fact]
    public void An_array_of_plain_values_survives_untouched()
    {
        Scrubbed("""{ "ids": [1, 2, 3], "nested": [[1], ["x"]] }""").GetRawText().ShouldBe("""{"ids":[1,2,3],"nested":[[1],["x"]]}""");
    }

    [Fact]
    public void Very_long_text_is_cut_and_marked_even_inside_arrays_and_objects()
    {
        var result = Scrubbed($$"""{ "notes": "{{new string('x', 5000)}}", "list": ["{{new string('y', 3000)}}"] }""");

        var notes = result.GetProperty("notes").GetString()!;
        notes.Length.ShouldBe(ActivityPayloadScrubber.MaxStringLength + ActivityPayloadScrubber.TruncationMarker.Length);
        notes.ShouldEndWith(ActivityPayloadScrubber.TruncationMarker);
        result.GetProperty("list")[0].GetString()!.ShouldEndWith(ActivityPayloadScrubber.TruncationMarker);
    }

    [Fact]
    public void Text_exactly_at_the_limit_is_left_alone()
    {
        var text = new string('y', ActivityPayloadScrubber.MaxStringLength);

        Scrubbed($$"""{ "notes": "{{text}}" }""").GetProperty("notes").GetString().ShouldBe(text);
    }
}

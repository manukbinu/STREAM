using System.Text.Json;
using CompanyERP.Common.Infrastructure.Outbox;

namespace CompanyERP.Persistence.Tests;

/// <summary>What an explicit activity says about its record: the name the writer gave, as <c>label</c> and <c>labels.record</c>, beside whatever else the writer said.</summary>
public sealed class ActivityMetadataTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public void Without_a_name_the_metadata_is_left_exactly_as_it_was()
    {
        ActivityMetadata.Labelled(null, null).ShouldBeNull();
        ActivityMetadata.Labelled(null, "  ").ShouldBeNull();
        ActivityMetadata.Labelled(Json("""{"reason":"x"}"""), null)!.Value.GetRawText().ShouldBe("""{"reason":"x"}""");
    }

    [Fact]
    public void A_name_with_no_metadata_makes_the_metadata()
    {
        ActivityMetadata.Labelled(null, "ada")!.Value.GetRawText().ShouldBe("""{"label":"ada","labels":{"record":"ada"}}""");
    }

    [Fact]
    public void A_name_is_added_beside_what_the_writer_already_said()
    {
        var merged = ActivityMetadata.Labelled(Json("""{"persistent":false}"""), "ada")!.Value;

        merged.GetProperty("persistent").GetBoolean().ShouldBeFalse();
        merged.GetProperty("label").GetString().ShouldBe("ada");
        merged.GetProperty("labels").GetProperty("record").GetString().ShouldBe("ada");
    }

    [Fact]
    public void Labels_the_writer_gave_are_kept_and_only_the_missing_name_is_added()
    {
        var merged = ActivityMetadata.Labelled(Json("""{"labels":{"company":"Acme","record":"the writer's own"}}"""), "ada")!.Value;

        merged.GetProperty("labels").GetProperty("company").GetString().ShouldBe("Acme");
        merged.GetProperty("labels").GetProperty("record").GetString().ShouldBe("the writer's own");
        merged.GetProperty("label").GetString().ShouldBe("ada");
    }

    [Fact]
    public void Metadata_that_is_not_an_object_is_kept_under_details_rather_than_lost()
    {
        var merged = ActivityMetadata.Labelled(Json("[1,2]"), "ada")!.Value;

        merged.GetProperty("details").GetArrayLength().ShouldBe(2);
        merged.GetProperty("labels").GetProperty("record").GetString().ShouldBe("ada");
        ActivityMetadata.Labelled(Json("null"), "ada")!.Value.GetProperty("label").GetString().ShouldBe("ada");
    }
}

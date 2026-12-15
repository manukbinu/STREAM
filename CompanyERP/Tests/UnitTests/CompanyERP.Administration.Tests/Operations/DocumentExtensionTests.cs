using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>
/// A document of a bid is called by what its bytes are (docs/adr/0059): the extension a kind of file goes by is a fact about the kind, so a PDF that was uploaded as <c>.hta</c> is offered back as a PDF
/// and what the browser called it decides nothing.
/// </summary>
public sealed class DocumentExtensionTests
{
    private const string Word = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string Excel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PowerPoint = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    [Theory]
    [InlineData("application/pdf", ".pdf")]
    [InlineData("image/png", ".png")]
    [InlineData("image/jpeg", ".jpg")]
    [InlineData("image/webp", ".webp")]
    [InlineData(Word, ".docx")]
    [InlineData(Excel, ".xlsx")]
    [InlineData(PowerPoint, ".pptx")]
    [InlineData("application/msword", ".doc")]
    [InlineData("application/vnd.ms-excel", ".xls")]
    [InlineData("application/vnd.ms-powerpoint", ".ppt")]
    [InlineData("application/zip", ".zip")]
    [InlineData("application/octet-stream", "")]
    [InlineData("", "")]
    public void Every_kind_of_file_that_is_taken_has_its_extension_and_nothing_else_has_one(string contentType, string extension) =>
        DocumentInspector.ExtensionOf(contentType).ShouldBe(extension);

    [Theory]
    [InlineData("application/pdf", ".pdf", true)]
    [InlineData("application/pdf", ".PDF", true)]
    [InlineData("application/pdf", ".hta", false)]
    [InlineData("application/pdf", "", false)]
    [InlineData("image/jpeg", ".jpg", true)]
    [InlineData("image/jpeg", ".jpeg", true)]
    [InlineData("image/jpeg", ".png", false)]
    [InlineData("image/png", ".jpeg", false)]
    [InlineData(Excel, ".xlsx", true)]
    [InlineData(Excel, ".xlsm", false)]
    [InlineData("application/octet-stream", ".bin", false)]
    public void An_extension_suits_a_kind_of_file_only_when_it_is_the_one_the_kind_goes_by(string contentType, string extension, bool suits) =>
        DocumentInspector.Suits(contentType, extension).ShouldBe(suits);

    [Theory]
    [InlineData("quote.hta", "application/pdf", "quote.pdf")]
    [InlineData("Quote.PDF", "application/pdf", "Quote.PDF")]
    [InlineData("datasheet", "image/png", "datasheet.png")]
    [InlineData("prices.xlsm", Excel, "prices.xlsx")]
    [InlineData("two.dots.bat", "application/zip", "two.dots.zip")]
    [InlineData("notes.txt", "application/octet-stream", "notes.txt")]
    public void A_name_keeps_its_extension_when_it_suits_what_the_file_is_and_takes_the_right_one_when_it_does_not(string name, string contentType, string expected) =>
        DocumentFileNames.WithExtensionOf(name, contentType, "document").ShouldBe(expected);

    [Fact]
    public void A_name_that_is_as_long_as_a_name_can_be_is_still_no_longer_with_the_extension_it_is_given()
    {
        var name = new string('n', DocumentFileNames.MaxLength - 4) + ".hta";
        name.Length.ShouldBe(DocumentFileNames.MaxLength);

        var renamed = DocumentFileNames.WithExtensionOf(name, "application/pdf", "document");

        renamed.Length.ShouldBeLessThanOrEqualTo(DocumentFileNames.MaxLength);
        renamed.ShouldEndWith(".pdf");
    }
}

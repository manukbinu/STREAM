using CompanyERP.Administration.Application.Media;
using CompanyERP.Administration.Domain.Media;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Settings;

/// <summary>Each way an upload is refused has its own stable code, is a validation failure against the field it is about, and says what to do.</summary>
public sealed class MediaErrorsTests
{
    [Theory]
    [InlineData(ImageProblem.Empty, "media.empty")]
    [InlineData(ImageProblem.UnsupportedFormat, "media.unsupported_type")]
    [InlineData(ImageProblem.UnsupportedEncoding, "media.unsupported_encoding")]
    [InlineData(ImageProblem.Truncated, "media.truncated")]
    [InlineData(ImageProblem.Animated, "media.animated")]
    [InlineData(ImageProblem.Corrupt, "media.corrupt")]
    public void Every_problem_with_a_file_has_a_code_of_its_own_against_the_file(ImageProblem problem, string code)
    {
        var error = MediaErrors.Refused(problem);

        error.Code.ShouldBe(code);
        error.Type.ShouldBe(ErrorType.Validation);
        error.FieldErrors!.Keys.ShouldBe(["file"]);
        error.FieldErrors["file"].Single().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_file_that_is_too_large_says_how_large_it_is_and_how_large_it_may_be()
    {
        var error = MediaErrors.TooLarge(MediaPurposes.Logo, 6_000_000);

        error.Code.ShouldBe("media.too_large");
        error.FieldErrors!["file"].Single().ShouldBe("The file is 5.7 MB. A login logo can be at most 5 MB.");
    }

    [Fact]
    public void A_picture_with_too_many_pixels_says_how_many_it_has_and_how_many_it_may()
    {
        var error = MediaErrors.DimensionsTooLarge(MediaPurposes.Background, new ImageInfo(ImageFormat.Png, 5000, 3000));

        error.Code.ShouldBe("media.dimensions_too_large");
        error.FieldErrors!["file"].Single().ShouldBe("The image is 5000 x 3000 pixels. A login background can be at most 4096 pixels on a side.");
    }

    [Fact]
    public void A_missing_file_and_an_unknown_purpose_are_ordinary_validation_failures_of_their_field()
    {
        MediaRequestErrors.NoFile().Code.ShouldBe("validation_failed");
        MediaRequestErrors.NoFile().FieldErrors!.Keys.ShouldBe(["file"]);
        MediaRequestErrors.Unreadable().Code.ShouldBe("validation_failed");
        MediaRequestErrors.TooLarge().Code.ShouldBe("media.too_large");
        MediaRequestErrors.TooLarge().FieldErrors!.Keys.ShouldBe(["file"]);

        var purpose = MediaErrors.PurposeUnknown();
        purpose.Code.ShouldBe("validation_failed");
        purpose.FieldErrors!["purpose"].Single().ShouldBe("Say what the image is for: login-logo or login-background.");
    }
}

using FluentAssertions;
using TourV.Application.Common;

namespace TourV.UnitTests.Places;

/// <summary>Image files accepted by the API upload and the admin place photos (QT04).</summary>
public class ImageUploadTests
{
    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("IMAGE/PNG")]
    [InlineData("image/webp")]
    public void Accepts_common_image_types_up_to_10_MB(string type) =>
        FluentActions.Invoking(() => ImageUpload.Validate(ImageUpload.MaxMb * 1024L * 1024, type)).Should().NotThrow();

    [Theory]
    [InlineData(0, "image/jpeg", "Vui lòng chọn ảnh.")]
    [InlineData(10L * 1024 * 1024 + 1, "image/jpeg", "Ảnh tối đa 10 MB.")]
    [InlineData(1000, "image/heic", "Chỉ hỗ trợ ảnh JPEG, PNG, WebP hoặc GIF.")]
    [InlineData(1000, null, "Chỉ hỗ trợ ảnh JPEG, PNG, WebP hoặc GIF.")]
    public void Refuses_empty_large_or_other_files(long length, string? type, string message) =>
        FluentActions.Invoking(() => ImageUpload.Validate(length, type)).Should().Throw<AppException>()
            .Which.Errors!["file"].Should().Equal(message);
}

using Fistix.TaskManager.ServiceLayer.Knowledge;

namespace Fistix.TaskManager.ServiceLayer.Tests;

public class PdfTextExtractorTests
{
    [Fact]
    public void Extract_Throws_WhenEmpty()
    {
        Assert.Throws<InvalidOperationException>(() => PdfTextExtractor.Extract([]));
    }

    [Fact]
    public void Extract_Throws_WhenBytesAreNotPdf()
    {
        Assert.ThrowsAny<Exception>(() => PdfTextExtractor.Extract("not a pdf"u8.ToArray()));
    }
}

namespace PDFtoZPL.FrameworkTests.NetStandard20Consumer
{
    public static class PageSelection
    {
        public static string ConvertLastPage(byte[] pdf, int dpi)
        {
            return Conversion.ConvertPdfPage(pdf, ^1, pdfOptions: new PdfOptions { Dpi = dpi });
        }
    }
}

using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PDFtoZPL.WebConverter.Models
{
    internal sealed class CodeSample(RenderRequest request)
    {
        public const string Password = "password: \"YOUR_PDF_PASSWORD\"";
        public string File => request.IsPdf
            ? "using var pdf = System.IO.File.OpenRead(\"input.pdf\");"
            : "using var image = System.IO.File.OpenRead(\"input" + ImageExtension + "\");";

        private string ImageExtension => System.IO.Path.GetExtension(request.File?.Name) is { Length: > 1 } extension
            && extension.Skip(1).All(char.IsAsciiLetterOrDigit) ? extension : ".png";

        public string Page => FormattableString.Invariant($"page: {request.PageIndex}");

        public string PdfOption(string name) => PdfArgument(name, request.GetPdfOptions());
        public string ZplOption(string name) => ZplArgument(name, request.GetZplOptions());

        public string Full()
        {
            var zplOptions = request.GetZplOptions();
            var zplDefaults = new ZplOptions();
            var arguments = new List<string> { request.IsPdf ? "pdf" : "image" };

            if (request.IsPdf)
            {
                arguments.Add(Page);
                if (!string.IsNullOrEmpty(request.Password))
                    arguments.Add(Password);

                var pdfOptions = request.GetPdfOptions();
                var pdfDefaults = new PdfOptions();
                var pdf = new List<string>();
                AddOption(nameof(pdfOptions.Dpi), pdfOptions.Dpi, pdfDefaults.Dpi);
                AddOption(nameof(pdfOptions.Width), pdfOptions.Width, pdfDefaults.Width);
                AddOption(nameof(pdfOptions.Height), pdfOptions.Height, pdfDefaults.Height);
                AddOption(nameof(pdfOptions.WithAnnotations), pdfOptions.WithAnnotations, pdfDefaults.WithAnnotations);
                AddOption(nameof(pdfOptions.WithFormFill), pdfOptions.WithFormFill, pdfDefaults.WithFormFill);
                AddOption(nameof(pdfOptions.WithAspectRatio), pdfOptions.WithAspectRatio, pdfDefaults.WithAspectRatio);
                AddOption(nameof(pdfOptions.Rotation), pdfOptions.Rotation, pdfDefaults.Rotation);
                AddOption(nameof(pdfOptions.AntiAliasing), pdfOptions.AntiAliasing, pdfDefaults.AntiAliasing);
                if (pdfOptions.BackgroundColor != SKColors.White)
                    pdf.Add(PdfArgument(nameof(pdfOptions.BackgroundColor), pdfOptions));
                AddOption(nameof(pdfOptions.Bounds), pdfOptions.Bounds, pdfDefaults.Bounds);
                AddOption(nameof(pdfOptions.UseTiling), pdfOptions.UseTiling, pdfDefaults.UseTiling);
                AddOption(nameof(pdfOptions.Grayscale), pdfOptions.Grayscale, pdfDefaults.Grayscale);
                AddOption(nameof(pdfOptions.DpiRelativeToBounds), pdfOptions.DpiRelativeToBounds, pdfDefaults.DpiRelativeToBounds);
                if (pdf.Count > 0)
                    arguments.Add(Options("pdfOptions", nameof(PdfOptions), pdf));

                void AddOption<T>(string name, T value, T defaultValue)
                {
                    if (!EqualityComparer<T>.Default.Equals(value, defaultValue))
                        pdf.Add(PdfArgument(name, pdfOptions));
                }
            }

            var zpl = new List<string>();
            AddZpl(nameof(zplOptions.EncodingKind), zplOptions.EncodingKind, zplDefaults.EncodingKind);
            AddZpl(nameof(zplOptions.GraphicFieldOnly), zplOptions.GraphicFieldOnly, zplDefaults.GraphicFieldOnly);
            AddZpl(nameof(zplOptions.SetLabelLength), zplOptions.SetLabelLength, zplDefaults.SetLabelLength);
            AddZpl(nameof(zplOptions.Threshold), zplOptions.Threshold, zplDefaults.Threshold);
            AddZpl(nameof(zplOptions.DitheringKind), zplOptions.DitheringKind, zplDefaults.DitheringKind);
            AddZpl(nameof(zplOptions.PrintQuantity), zplOptions.PrintQuantity, zplDefaults.PrintQuantity);
            AddZpl(nameof(zplOptions.LabelTop), zplOptions.LabelTop, zplDefaults.LabelTop);
            AddZpl(nameof(zplOptions.LabelShift), zplOptions.LabelShift, zplDefaults.LabelShift);
            AddZpl(nameof(zplOptions.SetPrintWidth), zplOptions.SetPrintWidth, zplDefaults.SetPrintWidth);
            if (zpl.Count > 0)
                arguments.Add(Options("zplOptions", nameof(ZplOptions), zpl));

            var method = request.IsPdf ? nameof(Conversion.ConvertPdfPage) : nameof(Conversion.ConvertBitmap);
            return $"{File}\n\nvar zpl = PDFtoZPL.Conversion.{method}({string.Join(",\n    ", arguments)});\n\n" +
                "System.IO.File.WriteAllText(\"output.txt\", zpl);";

            void AddZpl<T>(string name, T value, T defaultValue)
            {
                if (!EqualityComparer<T>.Default.Equals(value, defaultValue))
                    zpl.Add(ZplArgument(name, zplOptions));
            }
        }

        private static string Options(string argument, string type, List<string> options) =>
            $"{argument}: new PDFtoZPL.{type}(\n        {string.Join(",\n        ", options)})";

        private static string PdfArgument(string name, PdfOptions options) => $"{name}: " + (name switch
        {
            nameof(options.Dpi) => Integer(options.Dpi),
            nameof(options.Width) => Integer(options.Width),
            nameof(options.Height) => Integer(options.Height),
            nameof(options.Rotation) => $"PDFtoImage.PdfRotation.{options.Rotation}",
            nameof(options.WithAspectRatio) => Boolean(options.WithAspectRatio),
            nameof(options.WithAnnotations) => Boolean(options.WithAnnotations),
            nameof(options.WithFormFill) => Boolean(options.WithFormFill),
            nameof(options.UseTiling) => Boolean(options.UseTiling),
            nameof(options.Grayscale) => Boolean(options.Grayscale),
            nameof(options.DpiRelativeToBounds) => Boolean(options.DpiRelativeToBounds),
            nameof(options.AntiAliasing) => string.Join(" | ", options.AntiAliasing.ToString()
                .Split(", ").Select(flag => $"PDFtoImage.PdfAntiAliasing.{flag}")),
            nameof(options.BackgroundColor) => $"new SkiaSharp.SKColor(0x{(uint)options.BackgroundColor!.Value:X8})",
            nameof(options.Bounds) => options.Bounds is { } bounds
                ? FormattableString.Invariant($"new System.Drawing.RectangleF({bounds.X:R}f, {bounds.Y:R}f, {bounds.Width:R}f, {bounds.Height:R}f)")
                : "null",
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        });

        private static string ZplArgument(string name, ZplOptions options) => $"{name}: " + (name switch
        {
            nameof(options.EncodingKind) => $"PDFtoZPL.BitmapEncodingKind.{options.EncodingKind}",
            nameof(options.GraphicFieldOnly) => Boolean(options.GraphicFieldOnly),
            nameof(options.SetLabelLength) => Boolean(options.SetLabelLength),
            nameof(options.SetPrintWidth) => Boolean(options.SetPrintWidth),
            nameof(options.DitheringKind) => $"PDFtoZPL.DitheringKind.{options.DitheringKind}",
            nameof(options.Threshold) => Integer(options.Threshold),
            nameof(options.PrintQuantity) => options.PrintQuantity.ToString(CultureInfo.InvariantCulture),
            nameof(options.LabelTop) => Integer(options.LabelTop),
            nameof(options.LabelShift) => Integer(options.LabelShift),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        });

        private static string Boolean(bool value) => value ? "true" : "false";
        private static string Integer(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "null";
    }
}

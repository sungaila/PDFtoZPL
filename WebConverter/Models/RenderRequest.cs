using Microsoft.AspNetCore.Components.Forms;
using PDFtoImage;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace PDFtoZPL.WebConverter.Models
{
    public sealed class RenderRequest : IDisposable
    {
        public IBrowserFile? File { get; set; }
        public MemoryStream? Input { get; set; }
        public bool IsPdf => File == null || File.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase)
            || Path.GetExtension(File.Name).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        public string? Password { get; set; }

        public int Page { get; set; } = 1;
        public int PageIndex => Page - 1;

        public BitmapEncodingKind Encoding { get; set; } = BitmapEncodingKind.Base64Compressed;
        public DitheringKind Dithering { get; set; }

        public int Threshold { get; set; } = 128;

        public bool IncludeStartFormat { get; set; } = true;
        public bool SetLabelLength { get; set; } = true;
        public bool SetPrintWidth { get; set; } = true;
        public bool UsePrintQuantity { get; set; }
        public bool UseLabelTop { get; set; }
        public bool UseLabelShift { get; set; }

        public bool IsPrintQuantityActive => IncludeStartFormat && UsePrintQuantity;
        public bool IsLabelTopActive => IncludeStartFormat && UseLabelTop;
        public bool IsLabelShiftActive => IncludeStartFormat && UseLabelShift;

        public int PrintQuantity { get; set; } = 1;

        public int LabelTop { get; set; }

        public int LabelShift { get; set; }

        public int? Width { get; set; }

        public int? Height { get; set; }

        public int Dpi { get; set; } = new PdfOptions().Dpi;
        public bool UseDpi => Width == null && Height == null;
        public bool CanKeepAspectRatio => Width.HasValue != Height.HasValue;
        public PdfRotation Rotation { get; set; }
        public bool WithAnnotations { get; set; } = true;
        public bool WithFormFill { get; set; } = true;
        public bool Grayscale { get; set; }
        public bool WithAspectRatio { get; set; } = true;
        public bool AntiAliasingText { get; set; } = true;
        public bool AntiAliasingImages { get; set; } = true;
        public bool AntiAliasingPaths { get; set; } = true;
        public string BackgroundColor { get; set; } = "#FFFFFF";

        public int Opacity { get; set; } = 255;

        public bool UseBounds { get; set; }
        public float BoundsX { get; set; }
        public float BoundsY { get; set; }
        public float BoundsWidth { get; set; } = 1000;
        public float BoundsHeight { get; set; } = 1000;
        public bool UseTiling { get; set; } = true;
        public bool DpiRelativeToBounds { get; set; }

        public IEnumerable<(string Field, string Message)> Validate()
        {
            if (Threshold is < 0 or > 255)
                yield return (nameof(Threshold), "Threshold must be between 0 and 255.");
            if (IsPrintQuantityActive && PrintQuantity is < 1 or > 99999999)
                yield return (nameof(PrintQuantity), "Print quantity must be between 1 and 99,999,999.");
            if (IsLabelTopActive && LabelTop is < -120 or > 120)
                yield return (nameof(LabelTop), "Label top must be between −120 and 120 dots.");
            if (IsLabelShiftActive && LabelShift is < -9999 or > 9999)
                yield return (nameof(LabelShift), "Label shift must be between −9999 and 9999 dots.");

            if (!IsPdf)
                yield break;

            if (Page < 1)
                yield return (nameof(Page), "Page must be at least 1.");
            if (Width < 1)
                yield return (nameof(Width), "Width must be at least 1 pixel.");
            if (Height < 1)
                yield return (nameof(Height), "Height must be at least 1 pixel.");
            if (UseDpi && Dpi < 1)
                yield return (nameof(Dpi), "DPI must be at least 1.");
            if (Opacity is < 0 or > 255)
                yield return (nameof(Opacity), "Opacity must be between 0 and 255.");
        }

        public PdfOptions GetPdfOptions() => new(
            Dpi: UseDpi ? Dpi : new PdfOptions().Dpi,
            Width: Width,
            Height: Height,
            WithAnnotations: WithAnnotations,
            WithFormFill: WithFormFill,
            WithAspectRatio: CanKeepAspectRatio && WithAspectRatio,
            Rotation: Rotation,
            AntiAliasing: (AntiAliasingText ? PdfAntiAliasing.Text : 0)
                | (AntiAliasingImages ? PdfAntiAliasing.Images : 0)
                | (AntiAliasingPaths ? PdfAntiAliasing.Paths : 0),
            BackgroundColor: SKColor.Parse(BackgroundColor).WithAlpha((byte)Opacity),
            Bounds: UseBounds ? new RectangleF(BoundsX, BoundsY, BoundsWidth, BoundsHeight) : null,
            UseTiling: UseTiling,
            DpiRelativeToBounds: UseBounds && DpiRelativeToBounds,
            Grayscale: Grayscale);

        public ZplOptions GetZplOptions() => new(
            EncodingKind: Encoding,
            GraphicFieldOnly: !IncludeStartFormat,
            SetLabelLength: IncludeStartFormat && SetLabelLength,
            Threshold: (byte)Threshold,
            DitheringKind: Dithering,
            PrintQuantity: IsPrintQuantityActive ? (uint)PrintQuantity : 0,
            LabelTop: IsLabelTopActive ? (sbyte)LabelTop : (sbyte)0,
            LabelShift: IsLabelShiftActive ? (short)LabelShift : (short)0,
            SetPrintWidth: IncludeStartFormat && SetPrintWidth);

        public static string EncodingName(BitmapEncodingKind encoding) => encoding switch
        {
            BitmapEncodingKind.Hexadecimal => "Hexadecimal",
            BitmapEncodingKind.HexadecimalCompressed => "Hex (RLE)",
            BitmapEncodingKind.Base64 => "Base64 (B64)",
            BitmapEncodingKind.Base64Compressed => "Base64 (Z64)",
            _ => throw new ArgumentOutOfRangeException(nameof(encoding))
        };

        public static string DitheringName(DitheringKind dithering) => dithering switch
        {
            DitheringKind.None => "None",
            DitheringKind.FloydSteinberg => "Floyd–Steinberg",
            DitheringKind.Atkinson => "Atkinson",
            _ => throw new ArgumentOutOfRangeException(nameof(dithering))
        };

        public void Dispose()
        {
            Input?.Dispose();
            Input = null;
        }
    }
}

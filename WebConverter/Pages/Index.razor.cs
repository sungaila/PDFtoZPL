using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PDFtoImage.Exceptions;
using PDFtoZPL.WebConverter.Models;
using SkiaSharp;
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PDFtoZPL.WebConverter.Pages
{
    public partial class Index : IAsyncDisposable
    {
        private const long MaxAllowedSize = 250_000_000;
        private const string PageCountUnavailable = "Page count and dimensions are unavailable. You can still try converting the selected page.";

        [Inject] private ILogger<Index> Logger { get; set; } = default!;

        private RenderRequest Model { get; set; } = new();
        private EditContext form = default!;
        private ValidationMessageStore validationMessages = default!;
        private CodeSample Sample => new(Model);
        private ElementReference host, preview, previewTitle;
        private IJSObjectReference? module;
        private CancellationTokenSource? fileRead;
        private int? pageCount;
        private SizeF? pageSize;
        private SKSizeI? imageSize;
        private string? metadataWarning, error, status, copyStatus, resultStatus;
        private bool reading, rendering, showPassword, showResult, canShareText;
        private LabelResult? result;

        private sealed record LabelResult(string Zpl, string Name, string Description, string? PreviewUrl);

        protected override void OnInitialized() => BindForm();

        private void BindForm()
        {
            form = new EditContext(Model);
            validationMessages = new ValidationMessageStore(form);
            form.OnValidationRequested += (_, _) => ValidateOptions();
            form.OnFieldChanged += (_, _) =>
            {
                copyStatus = null;
                ValidateOptions();
                StateHasChanged();
            };
        }

        private void ValidateOptions()
        {
            validationMessages.Clear();
            foreach (var (field, message) in Model.Validate())
                validationMessages.Add(form.Field(field), message);
            form.NotifyValidationStateChanged();
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            try
            {
                if (firstRender)
                {
                    module = await JS.InvokeAsync<IJSObjectReference>("import", "./conversion.js");
                    canShareText = await module.InvokeAsync<bool>("canShareText");
                    await module.InvokeVoidAsync("connect", host);
                }

                if (showResult && result != null)
                {
                    showResult = false;
                    await module!.InvokeVoidAsync("reveal", preview, previewTitle, result.PreviewUrl);
                }
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Failed to initialize the converter or reveal the preview.");
                if (firstRender)
                    error = "Could not load the converter. Reload the page.";
                else
                    resultStatus = "Could not display the preview. The ZPL output is ready to download.";
                StateHasChanged();
            }
        }

        private static string Expanded(bool open) => open ? "true" : "false";

        private void TogglePassword() => showPassword = !showPassword;

        private void ClearResult()
        {
            result = null;
            showResult = false;
            status = error = resultStatus = null;

            try
            {
                if (module is IJSInProcessObjectReference js)
                    js.InvokeVoid("clearImage");
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Could not release the previous preview.");
            }
        }

        private void Reset()
        {
            fileRead?.Cancel();
            Model.Dispose();
            Model = new();
            BindForm();
            reading = rendering = showPassword = false;
            ClearMetadata();
            copyStatus = null;
            ClearResult();
        }

        private void ClearMetadata()
        {
            pageCount = null;
            pageSize = null;
            imageSize = null;
            metadataWarning = null;
        }

        private async Task SelectFile(InputFileChangeEventArgs selection)
        {
            fileRead?.Cancel();
            using var pending = new CancellationTokenSource();
            fileRead = pending;
            var token = pending.Token;
            ClearResult();
            rendering = false;
            Model.Dispose();
            if (Model.File != null)
            {
                Model.Password = null;
                showPassword = false;
            }
            Model.File = selection.File;
            Model.Page = 1;
            ValidateOptions();
            ClearMetadata();
            copyStatus = null;
            reading = true;

            var input = new MemoryStream();
            try
            {
                await using var source = selection.File.OpenReadStream(MaxAllowedSize, token);
                input.Capacity = (int)selection.File.Size;
                await source.CopyToAsync(input, token);
                token.ThrowIfCancellationRequested();
                Model.Input = input;
                ReadMetadata();
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                // A newer selection or reset owns the form now.
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Could not read the selected file.");
                error = selection.File.Size > MaxAllowedSize
                    ? "This file exceeds 250 MB. Choose a smaller file."
                    : "Could not read the file. Please select it again.";
            }
            finally
            {
                if (Model.Input != input)
                    input.Dispose();
                if (fileRead == pending)
                {
                    reading = false;
                    fileRead = null;
                }
            }
        }

        private string? Password => string.IsNullOrEmpty(Model.Password) ? null : Model.Password;

        private void ReadMetadata()
        {
            if (Model.Input is not { } input)
                return;

            ClearMetadata();
            error = null;
            try
            {
                input.Position = 0;
                if (Model.IsPdf)
                {
                    var count = PDFtoImage.Conversion.GetPageCount(input, leaveOpen: true, password: Password);
                    if (count > 0)
                        pageCount = count;
                }
                else
                {
                    using var stream = new SKManagedStream(input, false);
                    using var codec = SKCodec.Create(stream);
                    if (codec != null)
                        imageSize = codec.Info.Size;
                }
            }
            catch (PdfPasswordProtectedException)
            {
                showPassword = true;
                metadataWarning = "Enter or check the PDF password to read page details.";
            }
            catch (Exception ex)
            {
                Logger.LogDebug(ex, "Could not read file metadata.");
            }

            if (Model.IsPdf)
            {
                if (pageCount == null)
                    metadataWarning ??= PageCountUnavailable;
                ReadPageSize();
            }
            else if (imageSize == null)
            {
                metadataWarning = "Image dimensions are unavailable. You can still try converting this file.";
            }
        }

        private void ReadPageSize()
        {
            pageSize = null;
            try
            {
                if (Model.Input is not { } input || pageCount == null)
                    return;

                metadataWarning = null;
                if (Model.Page < 1 || Model.Page > pageCount)
                    return;

                input.Position = 0;
                var size = PDFtoImage.Conversion.GetPageSize(input, Model.PageIndex, leaveOpen: true, password: Password);
                if (size.Width > 0 && size.Height > 0 && float.IsFinite(size.Width) && float.IsFinite(size.Height))
                    pageSize = size;
            }
            catch (Exception ex)
            {
                Logger.LogDebug(ex, "Could not read PDF page dimensions.");
            }
            finally
            {
                if (pageCount.HasValue && Model.Page >= 1 && Model.Page <= pageCount && pageSize == null)
                    metadataWarning = $"Dimensions for page {Model.Page} are unavailable. You can still try converting this page.";

                if (!Model.UseBounds)
                {
                    Model.BoundsWidth = pageSize?.Width ?? 1000;
                    Model.BoundsHeight = pageSize?.Height ?? 1000;
                }
            }
        }

        private async Task InvalidSubmit()
        {
            if (module == null)
                return;

            try
            {
                await module.InvokeVoidAsync("showInvalidField", host);
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Could not focus the invalid field.");
            }
        }

        private async Task Submit()
        {
            if (rendering || reading || Model.Input is not { } input || module == null)
                return;

            ClearResult();
            rendering = true;
            var source = Model.IsPdf ? $"page {Model.Page}" : "the image";
            status = $"Converting {source} to ZPL.";
            try
            {
                // Let the browser present the status before synchronous WASM rendering.
                await module.InvokeVoidAsync("nextPaint");
                if (input != Model.Input)
                    return;

                input.Position = 0;
                var zplOptions = Model.GetZplOptions();
                var pdfOptions = Model.IsPdf ? Model.GetPdfOptions() : new PdfOptions();
                using var bitmap = Model.IsPdf
                    ? PDFtoImage.Conversion.ToImage(input, Model.PageIndex, leaveOpen: true, password: Password, options: pdfOptions)
                    : SKBitmap.Decode(input.GetBuffer().AsSpan(0, (int)input.Length))
                        ?? throw new InvalidDataException("This image could not be decoded. Check that the file is a supported image.");

                var zpl = Conversion.ConvertBitmap(bitmap, zplOptions);
                var page = Model.IsPdf ? $"Page {Model.Page} · " : "";
                var description = $"{page}{bitmap.Width} × {bitmap.Height} dots";
                var name = $"{Model.File!.Name}.txt";
                var previewUrl = await PreparePreview(bitmap, zplOptions);
                if (input != Model.Input)
                    return;

                result = new LabelResult(zpl, name, description, previewUrl);
                status = $"Conversion complete. {description}. ZPL download available.";
                showResult = true;
            }
            catch (Exception ex)
            {
                if (input != Model.Input)
                    return;

                Logger.LogWarning(ex, "Could not convert {Source} to ZPL.", source);
                status = null;
                var message = ex switch
                {
                    PdfPageNotFoundException => $"{ex.Message} Try another page.",
                    PdfPasswordProtectedException => "Enter or check the PDF password and try again.",
                    _ => ex.Message
                };
                error = $"Could not convert {source} to ZPL ({ex.GetType().Name}). {message}";
                if (ex is PdfPasswordProtectedException)
                    showPassword = true;
            }
            finally
            {
                if (input == Model.Input)
                    rendering = false;
            }
        }

        private async Task<string?> PreparePreview(SKBitmap bitmap, ZplOptions options)
        {
            try
            {
                using var monochrome = bitmap.ToMonochrome(options.Threshold, options.DitheringKind);
                var shifted = monochrome.ApplyShift(options.LabelTop, options.LabelShift);
                try
                {
                    using var output = new MemoryStream();
                    if (!shifted.Encode(output, SKEncodedImageFormat.Png, 100))
                        return null;

                    output.Position = 0;
                    using var stream = new DotNetStreamReference(output, leaveOpen: true);
                    return await module!.InvokeAsync<string?>("setImage", stream);
                }
                finally
                {
                    if (shifted != monochrome)
                        shifted.Dispose();
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Could not prepare the label preview.");
                return null;
            }
        }

        private async Task CopyCode()
        {
            try
            {
                await JS.InvokeVoidAsync("navigator.clipboard.writeText", Sample.Full());
                copyStatus = "Copied.";
            }
            catch (JSException ex)
            {
                Logger.LogDebug(ex, "Could not copy the C# example.");
                copyStatus = "Select the code above to copy it manually.";
            }
        }

        private Task CopyZpl() => UseResult("copyText", "ZPL copied.", "Open the ZPL output to copy it manually.", result?.Zpl);
        private Task Download() => UseResult("downloadText", null, "Could not download the ZPL output.", result?.Name, result?.Zpl);
        private Task ShareZpl() => UseResult("shareText", null, "Could not share the ZPL output. You can download or copy it.", result?.Zpl);

        private async Task UseResult(string action, string? success, string failure, params object?[] arguments)
        {
            if (result == null || module == null)
                return;

            resultStatus = null;
            try
            {
                await module.InvokeVoidAsync(action, arguments);
                resultStatus = success;
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "{Message}", failure);
                resultStatus = failure;
            }
        }

        public async ValueTask DisposeAsync()
        {
            fileRead?.Cancel();
            Model.Dispose();
            if (module != null)
            {
                try
                {
                    await module.InvokeVoidAsync("disconnect");
                    await module.DisposeAsync();
                }
                catch (JSException ex)
                {
                    Logger.LogWarning(ex, "Could not disconnect the converter.");
                }
            }
        }
    }
}

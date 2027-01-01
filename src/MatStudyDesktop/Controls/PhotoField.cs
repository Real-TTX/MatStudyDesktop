using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MatDesktop;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Controls;

/// <summary>The photos of an entry: those it has, those that are added by choosing or dropping them, and a cross on each.</summary>
internal sealed class PhotoField : WrapPanel
{
    private const double Side = 104;
    private readonly Window _window;
    private readonly Study _study;
    private readonly Action<Func<Task>> _run;
    private readonly IReadOnlyList<Photo> _kept;
    private readonly int _most;
    private readonly string _field;
    private readonly List<Picture> _added = [];
    private readonly List<long> _removed = [];

    /// <param name="kept">What the entry has already.</param>
    /// <param name="field">Where the form shows what is wrong.</param>
    /// <param name="run">What a button of the page starts, with its errors.</param>
    public PhotoField(Window window, Study study, IReadOnlyList<Photo> kept, int most, string field, Action<Func<Task>> run)
    {
        (_window, _study, _kept, _most, _field, _run) = (window, study, kept, most, field, run);
        Show();
    }

    public IReadOnlyList<Picture> Added => _added;
    public IReadOnlyList<long> Removed => _removed;
    private int Count => _kept.Count - _removed.Count + _added.Count;

    /// <summary>Photos that are dropped somewhere on this page are added.</summary>
    public void TakeDropsOn(Control page)
    {
        DragDrop.SetAllowDrop(page, true);
        page.AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        page.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            // The files are gone once this has returned.
            var files = (e.DataTransfer.TryGetFiles() ?? []).OfType<IStorageFile>().ToList();
            _run(async () => Add(await Pictures.ReadAsync(files)));
        });
    }

    internal void Add(IReadOnlyList<Picture> pictures)
    {
        var room = _most - Count;
        _added.AddRange(pictures.Take(room));
        Show();
        if (pictures.Count > room) throw new Pages.FormException(_field, F("Höchstens {0} Fotos.", "At most {0} photos.", _most));
    }

    private void Show()
    {
        Children.Clear();
        foreach (var (photo, at) in _kept.Select((photo, at) => (photo, at + 1)))
        {
            if (_removed.Contains(photo.Id)) continue;
            Children.Add(Tile(new PhotoView(_study, photo.Id, 2 * (int)Side, F("Foto {0}", "Photo {0}", at)), F("Foto {0} entfernen", "Remove photo {0}", at), () => _removed.Add(photo.Id)));
        }
        foreach (var picture in _added)
            Children.Add(Tile(new Border { ClipToBounds = true, Child = new Image { Source = PhotoView.Decode(picture.Data, 2 * (int)Side), Stretch = Stretch.UniformToFill } }.Named(picture.Name), F("„{0}“ entfernen", "Remove “{0}”", picture.Name), () => _added.Remove(picture)));
        if (Count >= _most) return;
        var words = Ui.Text(T("Foto wählen", "Choose a photo"), "MatText.Muted");
        words.TextAlignment = TextAlignment.Center;
        var choose = new Button
        {
            Width = Side, Height = Side, Padding = new Thickness(6), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(10), HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel { Spacing = 6, Children = { new MatIcon { Icon = "image", Size = 24, HorizontalAlignment = HorizontalAlignment.Center }.Use(MatIcon.ForegroundProperty, "Mat.AccentText"), words } }
        }.Named(T("Foto wählen", "Choose a photo"));
        choose.Click += (_, _) => _run(async () => Add(await Pictures.PickAsync(_window)));
        Children.Add(choose);
    }

    private Panel Tile(Border picture, string remove, Action without)
    {
        picture.CornerRadius = new CornerRadius(10);
        var cross = new Button
        {
            Width = 26, Height = 26, MinHeight = 0, Padding = default, CornerRadius = new CornerRadius(13), Margin = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Center, Content = new MatIcon { Icon = "x", Size = 14 }
        }.Named(remove);
        ToolTip.SetTip(cross, remove);
        cross.Click += (_, _) =>
        {
            without();
            Show();
        };
        return new Panel { Width = Side, Height = Side, Margin = new Thickness(0, 0, 10, 10), Children = { picture, cross } };
    }
}

/// <summary>Photos of this computer, as small as the server needs them.</summary>
internal static class Pictures
{
    /// <summary>The longer side of a photo that is sent, as in the browser.</summary>
    private const int Side = 2048;

    public static async Task<IReadOnlyList<Picture>> PickAsync(Window window) => await ReadAsync(await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
        Title = T("Fotos wählen", "Choose photos"), AllowMultiple = true,
        FileTypeFilter = [new FilePickerFileType(T("Fotos", "Photos")) { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.gif"], MimeTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"], AppleUniformTypeIdentifiers = ["public.jpeg", "public.png", "org.webmproject.webp", "com.compuserve.gif"] }]
    }));

    public static async Task<IReadOnlyList<Picture>> ReadAsync(IReadOnlyList<IStorageFile> files)
    {
        List<Picture> pictures = [];
        foreach (var file in files)
        {
            await using var stream = await file.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            var data = memory.ToArray();
            pictures.Add(new Picture(file.Name, await Task.Run(() => Smaller(data)) ?? throw new IOException(F("„{0}“ ist kein Foto, das MatStudy lesen kann.", "“{0}” is not a photo MatStudy can read.", file.Name))));
        }
        return pictures;
    }

    /// <summary>Smaller, upright and without what the camera has written into it. null when it is no photo.</summary>
    internal static byte[]? Smaller(byte[] data)
    {
        using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(data));
        using var read = codec is null ? null : SkiaSharp.SKBitmap.Decode(codec);
        if (read is null) return null;
        var isTurned = codec!.EncodedOrigin is SkiaSharp.SKEncodedOrigin.LeftTop or SkiaSharp.SKEncodedOrigin.RightTop or SkiaSharp.SKEncodedOrigin.RightBottom or SkiaSharp.SKEncodedOrigin.LeftBottom;
        var (width, height) = isTurned ? (read.Height, read.Width) : (read.Width, read.Height);
        var scale = Math.Min(1f, (float)Side / Math.Max(width, height));
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale))));
        var canvas = surface.Canvas;
        // What is transparent becomes paper.
        canvas.Clear(SkiaSharp.SKColors.White);
        canvas.Scale(scale);
        switch (codec.EncodedOrigin)
        {
            case SkiaSharp.SKEncodedOrigin.TopRight: canvas.Translate(width, 0); canvas.Scale(-1, 1); break;
            case SkiaSharp.SKEncodedOrigin.BottomRight: canvas.Translate(width, height); canvas.RotateDegrees(180); break;
            case SkiaSharp.SKEncodedOrigin.BottomLeft: canvas.Translate(0, height); canvas.Scale(1, -1); break;
            case SkiaSharp.SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SkiaSharp.SKEncodedOrigin.RightTop: canvas.Translate(width, 0); canvas.RotateDegrees(90); break;
            case SkiaSharp.SKEncodedOrigin.RightBottom: canvas.Translate(width, height); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SkiaSharp.SKEncodedOrigin.LeftBottom: canvas.Translate(0, height); canvas.RotateDegrees(-90); break;
        }
        using var paint = new SkiaSharp.SKPaint { IsAntialias = true, FilterQuality = SkiaSharp.SKFilterQuality.High };
        using var image = SkiaSharp.SKImage.FromBitmap(read);
        canvas.DrawImage(image, 0, 0, paint);
        using var shot = surface.Snapshot();
        using var jpeg = shot.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        return jpeg.ToArray();
    }
}

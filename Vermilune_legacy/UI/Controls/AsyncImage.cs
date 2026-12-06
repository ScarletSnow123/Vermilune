using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vermilune.Core;

namespace Vermilune.UI.Controls;

/// <summary>异步加载远端图标，带内存/磁盘缓存，避免列表滚动时卡住 UI。</summary>
public sealed class AsyncImage : Image
{
    private const int MaxMemoryItems = 256;
    private static readonly ConcurrentDictionary<string, BitmapSource> Memory = new();
    private static readonly ConcurrentDictionary<string, Task<BitmapSource?>> Pending = new();

    public static readonly DependencyProperty UriProperty = DependencyProperty.Register(
        nameof(Uri), typeof(string), typeof(AsyncImage),
        new PropertyMetadata("", OnUriChanged));

    public string Uri
    {
        get => (string)GetValue(UriProperty);
        set => SetValue(UriProperty, value);
    }

    private int _loadToken;

    private static void OnUriChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AsyncImage image) image.ScheduleLoad(e.NewValue as string);
    }

    private async void ScheduleLoad(string? url)
    {
        var token = ++_loadToken;
        // 快速滚动时先跳过中间项，停稳后再真正加载图标。
        await Task.Delay(120);
        if (token != _loadToken) return;
        await LoadAsync(url);
    }

    public static readonly DependencyProperty CropProperty = DependencyProperty.Register(
        nameof(Crop), typeof(Int32Rect), typeof(AsyncImage),
        new PropertyMetadata(new Int32Rect(0, 0, 0, 0), OnCropChanged));

    public Int32Rect Crop
    {
        get => (Int32Rect)GetValue(CropProperty);
        set => SetValue(CropProperty, value);
    }

    private static void OnCropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AsyncImage image) image.ScheduleLoad(image.Uri);
    }

    private async Task LoadAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        var full = Crop.Width > 0 && Crop.Height > 0;
        var key = full ? url + "|full" : url;
        var source = CropBitmap(Memory.TryGetValue(key, out var cached) ? cached : await LoadSourceAsync(url, full));
        if (string.Equals(Uri, url, StringComparison.Ordinal)) Source = source;
    }

    private async Task<BitmapSource?> LoadSourceAsync(string url, bool full)
    {
        var key = full ? url + "|full" : url;
        var task = Pending.GetOrAdd(key, _ => LoadCoreAsync(url, full));
        var bitmap = await task;
        Pending.TryRemove(key, out _);
        if (bitmap is null) return null;
        Memory[key] = bitmap;
        if (Memory.Count > MaxMemoryItems)
        {
            foreach (var stale in Memory.Keys.Take(Memory.Count - MaxMemoryItems / 2).ToList())
                Memory.TryRemove(stale, out _);
        }
        return bitmap;
    }

    private BitmapSource? CropBitmap(BitmapSource? bitmap)
    {
        if (bitmap is null) return null;
        var crop = Crop;
        if (crop.Width <= 0 || crop.Height <= 0) return bitmap;
        if (crop.X < 0 || crop.Y < 0 || crop.X + crop.Width > bitmap.PixelWidth || crop.Y + crop.Height > bitmap.PixelHeight)
            return bitmap;
        return new CroppedBitmap(bitmap, crop);
    }

    private static async Task<BitmapSource?> LoadCoreAsync(string url, bool full)
    {
        try
        {
            var cache = CachePath(url);
            byte[] bytes;
            if (File.Exists(cache) && new FileInfo(cache).Length > 32)
            {
                bytes = await File.ReadAllBytesAsync(cache);
            }
            else
            {
                bytes = await HttpService.GetBytesAsync(url, CancellationToken.None);
                Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
                await File.WriteAllBytesAsync(cache, bytes);
            }

            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            // 先完整解码，再缩小。直接设置 DecodePixelWidth 在部分 WebP 图标上会失败，
            // 导致列表图标整块消失；TransformedBitmap 对 WebP/PNG 都更稳。
            if (full || image.PixelWidth <= 128) return image;
            var scale = 128.0 / image.PixelWidth;
            var resized = new TransformedBitmap(image, new ScaleTransform(scale, scale));
            resized.Freeze();
            return resized;
        }
        catch (Exception ex)
        {
            Log.Warn("图标解码失败：" + url + " " + ex.Message);
            return null;
        }
    }

    private static string CachePath(string url)
    {
        // 可读的缓存名：icons/<域名>/<文件名>-<6 位后缀>.img
        // 后缀只为区分不同 URL 的同名图片，不再拿整串哈希当文件名。
        var host = "img";
        var name = "icon";
        try
        {
            if (System.Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                if (!string.IsNullOrWhiteSpace(uri.Host)) host = AppPaths.SafeFilePart(uri.Host, 40);
                var leaf = Path.GetFileNameWithoutExtension(System.Uri.UnescapeDataString(uri.AbsolutePath));
                if (!string.IsNullOrWhiteSpace(leaf)) name = AppPaths.SafeFilePart(leaf, 40);
            }
        }
        catch { }

        var suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..6].ToLowerInvariant();
        return Path.Combine(AppPaths.CacheDir, "icons", host, $"{name}-{suffix}.img");
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using ZLogger;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 统一的图片缩略图磁盘缓存与并发解码限流服务.
/// 用于规避 Windows HEIF/HEVC WIC 解码器忽略 DecodePixelWidth 以及高并发解码导致的原生内存尖峰.
/// </summary>
internal sealed partial class ImageCacheService : IImageCacheService
{
    public const string HttpClientName = "ImageCacheClient";

    private const int MaxConcurrentDownloads = 6;
    private const int MaxConcurrentDecodes = 1;
    private const long MaxCacheBytes = 64L * 1024 * 1024;
    private const long TrimTargetBytes = 32L * 1024 * 1024;
    private const int TrimWriteInterval = 40;
    private const int MaxMemoryIndexEntries = 512;
    private const long JpegFastPathMaxBytes = 150L * 1024;
    private static readonly TimeSpan StaleTempFileAge = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TouchInterval = TimeSpan.FromHours(12);
    private static readonly int[] WidthBuckets = [128, 256, 384, 512, 768, 1024];

    private readonly IPathService _pathService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ImageCacheService> _logger;
    private readonly SemaphoreSlim _downloadSemaphore = new(
        MaxConcurrentDownloads,
        MaxConcurrentDownloads
    );
    private readonly SemaphoreSlim _decodeSemaphore = new(
        MaxConcurrentDecodes,
        MaxConcurrentDecodes
    );

    private readonly Lock _inflightLock = new();
    private readonly Dictionary<string, InFlightEntry> _inflight = [with(StringComparer.Ordinal)];

    private readonly Lock _indexLock = new();
    private readonly Dictionary<string, LinkedListNode<CacheIndexEntry>> _memoryIndex =
    [
        with(StringComparer.Ordinal),
    ];
    private readonly LinkedList<CacheIndexEntry> _memoryLru = new();

    private int _writesSinceTrim;
    private int _isTrimming;

    public ImageCacheService(
        IPathService pathService,
        IHttpClientFactory httpClientFactory,
        ILogger<ImageCacheService> logger
    )
    {
        _pathService = pathService;
        _httpClientFactory = httpClientFactory;
        _logger = logger;

        _ = Task.Run(CleanupStaleTempFiles);
    }

    /// <inheritdoc/>
    public async Task<Uri?> GetCachedImageUriAsync(
        Uri sourceUri,
        int targetPhysicalWidth,
        CancellationToken cancellationToken = default
    )
    {
        if (sourceUri.Scheme is not ("http" or "https"))
        {
            return sourceUri;
        }

        int bucketWidth = BucketWidth(targetPhysicalWidth);
        (string cacheKey, string? higherQualityKey) = BuildCacheKeys(sourceUri, bucketWidth);
        string finalPath = GetFinalFilePath(cacheKey);

        if (
            higherQualityKey is not null
            && TryGetCachedPath(
                higherQualityKey,
                GetFinalFilePath(higherQualityKey),
                out Uri? higherQualityUri
            )
        )
        {
            return higherQualityUri;
        }

        if (TryGetCachedPath(cacheKey, finalPath, out Uri? cachedUri))
        {
            return cachedUri;
        }

        InFlightEntry entry;
        lock (_inflightLock)
        {
            if (!_inflight.TryGetValue(cacheKey, out entry!))
            {
                entry = new InFlightEntry { WaiterCount = 1 };
                _inflight[cacheKey] = entry;
                InFlightEntry capturedEntry = entry;
                capturedEntry.WorkTask = Task.Run(() =>
                    RunFetchAndTranscodeAsync(
                        cacheKey,
                        sourceUri,
                        bucketWidth,
                        finalPath,
                        capturedEntry
                    )
                );
            }
            else
            {
                entry.WaiterCount++;
            }
        }

        try
        {
            return await entry.WorkTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ReleaseWaiter(cacheKey, entry);
        }
    }

    /// <inheritdoc/>
    public void ClearMemoryIndex()
    {
        lock (_indexLock)
        {
            _memoryIndex.Clear();
            _memoryLru.Clear();
        }
    }

    private async Task<Uri?> RunFetchAndTranscodeAsync(
        string cacheKey,
        Uri sourceUri,
        int bucketWidth,
        string finalPath,
        InFlightEntry entry
    )
    {
        CancellationToken ct = entry.Cts.Token;
        string dir = _pathService.ImageCacheFolderPath;
        string rawTempPath = Path.Combine(dir, $"{cacheKey}_{Guid.NewGuid():N}.raw.tmp");
        string outTempPath = Path.Combine(dir, $"{cacheKey}_{Guid.NewGuid():N}.jpg.tmp");

        try
        {
            if (TryGetCachedPath(cacheKey, finalPath, out Uri? alreadyCached))
            {
                return alreadyCached;
            }

            Directory.CreateDirectory(dir);

            // 1. 下载阶段（高并发 IO，避免阻塞解码器）
            bool isSmallJpeg = false;
            await _downloadSemaphore.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (ct.IsCancellationRequested || !HasActiveWaiters(entry))
                {
                    return null;
                }

                Directory.CreateDirectory(dir);

                HttpClient client = _httpClientFactory.CreateClient(HttpClientName);
                using HttpResponseMessage response = await client
                    .GetAsync(sourceUri, HttpCompletionOption.ResponseHeadersRead, ct)
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                long writtenBytes;
                await using (
                    FileStream rawStream = new(
                        rawTempPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None,
                        bufferSize: 16 * 1024,
                        useAsync: true
                    )
                )
                {
                    await response.Content.CopyToAsync(rawStream, ct).ConfigureAwait(false);
                    writtenBytes = rawStream.Length;
                }

                string? mediaType = response.Content.Headers.ContentType?.MediaType;
                isSmallJpeg =
                    string.Equals(mediaType, "image/jpeg", StringComparison.OrdinalIgnoreCase)
                    && writtenBytes is > 0 and <= JpegFastPathMaxBytes;
            }
            finally
            {
                _downloadSemaphore.Release();
            }

            ct.ThrowIfCancellationRequested();

            // 小体积 JPEG 无需重编码，交由 BitmapImage 按 DecodePixelWidth 原生缩采样
            if (isSmallJpeg)
            {
                Directory.CreateDirectory(dir);
                File.Move(rawTempPath, finalPath, overwrite: true);
                RecordCacheWrite(cacheKey, finalPath);
                return new Uri(finalPath, UriKind.Absolute);
            }

            // 2. 解码与转码阶段（严格限流，控制 HEIC/HEVC 原生内存瞬时增量）
            await _decodeSemaphore.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (ct.IsCancellationRequested || !HasActiveWaiters(entry))
                {
                    return null;
                }

                bool encoded = TranscodeWithWic(
                    rawTempPath,
                    outTempPath,
                    bucketWidth,
                    sourceUri,
                    ct
                );
                if (!encoded)
                {
                    return null;
                }
            }
            finally
            {
                _decodeSemaphore.Release();
            }

            Directory.CreateDirectory(dir);
            File.Move(outTempPath, finalPath, overwrite: true);
            RecordCacheWrite(cacheKey, finalPath);
            return new Uri(finalPath, UriKind.Absolute);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"[ImageCacheService] Failed to cache image '{sourceUri}'.");
            return null;
        }
        finally
        {
            TryDeleteFile(rawTempPath);
            TryDeleteFile(outTempPath);

            lock (_inflightLock)
            {
                entry.Completed = true;
                if (
                    _inflight.TryGetValue(cacheKey, out InFlightEntry? current)
                    && ReferenceEquals(current, entry)
                )
                {
                    _inflight.Remove(cacheKey);
                }
            }

            entry.Cts.Dispose();
        }
    }

    /// <summary>
    /// 直接通过原生 WIC COM 接口完成解码、缩放与 JPEG 编码，并在返回前确定性 Release 全部 COM 对象，
    /// 避免 WinRT BitmapDecoder/BitmapEncoder 无 IDisposable 导致的 HEIF/HEVC 原生解码器堆积至 GC 终结阶段.
    /// </summary>
    private unsafe bool TranscodeWithWic(
        string rawTempPath,
        string outTempPath,
        int maxPixelWidth,
        Uri sourceUri,
        CancellationToken cancellationToken
    )
    {
        if (!File.Exists(rawTempPath))
        {
            return false;
        }

        HRESULT comInitHr = PInvoke.CoInitializeEx(null, COINIT.COINIT_MULTITHREADED);
        bool shouldUninit = comInitHr.Succeeded;

        IWICImagingFactory* factory = null;
        IWICBitmapDecoder* decoder = null;
        IWICBitmapFrameDecode* frame = null;
        IWICBitmapScaler* scaler = null;
        IWICFormatConverter* converter = null;
        IWICStream* outStream = null;
        IWICBitmapEncoder* encoder = null;
        IWICBitmapFrameEncode* frameEncode = null;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            HRESULT hr = PInvoke.CoCreateInstance(
                in PInvoke.CLSID_WICImagingFactory,
                null,
                CLSCTX.CLSCTX_INPROC_SERVER,
                out factory
            );
            if (hr.Failed || factory is null)
            {
                _logger.ZLogWarning(
                    $"[ImageCacheService] CoCreateInstance(WICImagingFactory) failed: 0x{hr.Value:X8} for '{sourceUri}'."
                );
                return false;
            }

            fixed (char* pIn = rawTempPath)
            {
                decoder = factory->CreateDecoderFromFilename(
                    pIn,
                    null,
                    GENERIC_ACCESS_RIGHTS.GENERIC_READ,
                    WICDecodeOptions.WICDecodeMetadataCacheOnDemand
                );
            }

            if (decoder is null)
            {
                _logger.ZLogWarning(
                    $"[ImageCacheService] CreateDecoderFromFilename returned null for '{sourceUri}'."
                );
                return false;
            }

            decoder->GetFrame(0, &frame);
            if (frame is null)
            {
                _logger.ZLogWarning(
                    $"[ImageCacheService] GetFrame(0) returned null for '{sourceUri}'."
                );
                return false;
            }

            uint srcWidth;
            uint srcHeight;
            frame->GetSize(&srcWidth, &srcHeight);
            if (srcWidth == 0 || srcHeight == 0)
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            uint targetWidth = srcWidth > maxPixelWidth ? (uint)maxPixelWidth : srcWidth;
            uint targetHeight =
                srcWidth > maxPixelWidth
                    ? Math.Max(1u, (uint)Math.Round(srcHeight * (double)maxPixelWidth / srcWidth))
                    : srcHeight;

            IWICBitmapSource* source = (IWICBitmapSource*)frame;
            if (srcWidth > maxPixelWidth)
            {
                factory->CreateBitmapScaler(&scaler);
                if (scaler is null)
                {
                    return false;
                }

                scaler->Initialize(
                    source,
                    targetWidth,
                    targetHeight,
                    WICBitmapInterpolationMode.WICBitmapInterpolationModeFant
                );
                source = (IWICBitmapSource*)scaler;
            }

            factory->CreateFormatConverter(&converter);
            if (converter is null)
            {
                return false;
            }

            Guid bgr24 = PInvoke.GUID_WICPixelFormat24bppBGR;
            converter->Initialize(
                source,
                &bgr24,
                WICBitmapDitherType.WICBitmapDitherTypeNone,
                null,
                0.0,
                WICBitmapPaletteType.WICBitmapPaletteTypeCustom
            );

            cancellationToken.ThrowIfCancellationRequested();

            string? outDir = Path.GetDirectoryName(outTempPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            factory->CreateStream(&outStream);
            if (outStream is null)
            {
                return false;
            }

            fixed (char* pOut = outTempPath)
            {
                outStream->InitializeFromFilename(pOut, (uint)GENERIC_ACCESS_RIGHTS.GENERIC_WRITE);
            }

            Guid jpegContainer = PInvoke.GUID_ContainerFormatJpeg;
            encoder = factory->CreateEncoder(&jpegContainer, null);
            if (encoder is null)
            {
                return false;
            }

            encoder->Initialize(
                (IStream*)outStream,
                WICBitmapEncoderCacheOption.WICBitmapEncoderNoCache
            );
            encoder->CreateNewFrame(&frameEncode, null);
            if (frameEncode is null)
            {
                return false;
            }

            frameEncode->Initialize(null);
            frameEncode->SetSize(targetWidth, targetHeight);
            Guid encodeFormat = PInvoke.GUID_WICPixelFormat24bppBGR;
            frameEncode->SetPixelFormat(&encodeFormat);
            frameEncode->WriteSource((IWICBitmapSource*)converter, null);
            frameEncode->Commit();
            encoder->Commit();
            return true;
        }
        finally
        {
            if (frameEncode is not null)
            {
                frameEncode->Release();
            }

            if (encoder is not null)
            {
                encoder->Release();
            }

            if (outStream is not null)
            {
                outStream->Release();
            }

            if (converter is not null)
            {
                converter->Release();
            }

            if (scaler is not null)
            {
                scaler->Release();
            }

            if (frame is not null)
            {
                frame->Release();
            }

            if (decoder is not null)
            {
                decoder->Release();
            }

            if (factory is not null)
            {
                factory->Release();
            }

            if (shouldUninit)
            {
                PInvoke.CoUninitialize();
            }
        }
    }

    private bool HasActiveWaiters(InFlightEntry entry)
    {
        lock (_inflightLock)
        {
            return entry.WaiterCount > 0;
        }
    }

    private void ReleaseWaiter(string cacheKey, InFlightEntry entry)
    {
        bool shouldCancel = false;
        lock (_inflightLock)
        {
            entry.WaiterCount--;
            if (entry.WaiterCount <= 0 && !entry.Completed)
            {
                if (
                    _inflight.TryGetValue(cacheKey, out InFlightEntry? current)
                    && ReferenceEquals(current, entry)
                )
                {
                    _inflight.Remove(cacheKey);
                }

                shouldCancel = true;
            }
        }

        if (shouldCancel)
        {
            try
            {
                entry.Cts.Cancel();
            }
            catch (ObjectDisposedException) { }
        }
    }

    private bool TryGetCachedPath(string cacheKey, string finalPath, out Uri? cachedUri)
    {
        string? indexedPath = null;
        lock (_indexLock)
        {
            if (_memoryIndex.TryGetValue(cacheKey, out LinkedListNode<CacheIndexEntry>? node))
            {
                _memoryLru.Remove(node);
                _memoryLru.AddFirst(node);
                indexedPath = node.Value.FilePath;
            }
        }

        string candidatePath = indexedPath ?? finalPath;
        if (File.Exists(candidatePath))
        {
            if (indexedPath is null)
            {
                AddOrTouchMemoryIndex(cacheKey, candidatePath);
            }

            TouchFileIfOld(candidatePath);
            cachedUri = new Uri(candidatePath, UriKind.Absolute);
            return true;
        }

        if (indexedPath is not null)
        {
            RemoveFromMemoryIndex(cacheKey);
        }

        cachedUri = null;
        return false;
    }

    private void RecordCacheWrite(string cacheKey, string finalPath)
    {
        AddOrTouchMemoryIndex(cacheKey, finalPath);
        if (Interlocked.Increment(ref _writesSinceTrim) >= TrimWriteInterval)
        {
            Interlocked.Exchange(ref _writesSinceTrim, 0);
            ScheduleTrimIfNeeded();
        }
    }

    private void AddOrTouchMemoryIndex(string cacheKey, string filePath)
    {
        lock (_indexLock)
        {
            if (_memoryIndex.TryGetValue(cacheKey, out LinkedListNode<CacheIndexEntry>? existing))
            {
                existing.Value.FilePath = filePath;
                _memoryLru.Remove(existing);
                _memoryLru.AddFirst(existing);
                return;
            }

            LinkedListNode<CacheIndexEntry> node = _memoryLru.AddFirst(
                new CacheIndexEntry(cacheKey, filePath)
            );
            _memoryIndex[cacheKey] = node;

            while (_memoryLru.Count > MaxMemoryIndexEntries && _memoryLru.Last is { } oldest)
            {
                _memoryLru.RemoveLast();
                _memoryIndex.Remove(oldest.Value.Key);
            }
        }
    }

    private void RemoveFromMemoryIndex(string cacheKey)
    {
        lock (_indexLock)
        {
            if (_memoryIndex.Remove(cacheKey, out LinkedListNode<CacheIndexEntry>? node))
            {
                _memoryLru.Remove(node);
            }
        }
    }

    private void ScheduleTrimIfNeeded()
    {
        if (Interlocked.CompareExchange(ref _isTrimming, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                TrimCacheDirectory();
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"[ImageCacheService] Cache trim failed.");
            }
            finally
            {
                Interlocked.Exchange(ref _isTrimming, 0);
            }
        });
    }

    private void CleanupStaleTempFiles()
    {
        try
        {
            string dir = _pathService.ImageCacheFolderPath;
            if (!Directory.Exists(dir))
            {
                return;
            }

            DateTime cutoff = DateTime.UtcNow - StaleTempFileAge;
            foreach (string file in Directory.EnumerateFiles(dir, "*.tmp"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private void TrimCacheDirectory()
    {
        string dir = _pathService.ImageCacheFolderPath;
        if (!Directory.Exists(dir))
        {
            return;
        }

        CleanupStaleTempFiles();

        List<FileInfo> files = [];
        long totalBytes = 0;
        DirectoryInfo dirInfo = new(dir);
        foreach (FileInfo fi in dirInfo.EnumerateFiles("*.jpg"))
        {
            files.Add(fi);
            totalBytes += fi.Length;
        }

        if (totalBytes <= MaxCacheBytes)
        {
            return;
        }

        files.Sort((a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
        foreach (FileInfo fi in files)
        {
            if (totalBytes <= TrimTargetBytes)
            {
                break;
            }

            try
            {
                long size = fi.Length;
                fi.Delete();
                totalBytes -= size;
                string key = Path.GetFileNameWithoutExtension(fi.Name);
                RemoveFromMemoryIndex(key);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void TouchFileIfOld(string path)
    {
        try
        {
            DateTime now = DateTime.UtcNow;
            if (now - File.GetLastWriteTimeUtc(path) >= TouchInterval)
            {
                File.SetLastWriteTimeUtc(path, now);
            }
        }
        catch { }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch { }
    }

    private static int BucketWidth(int targetPhysicalWidth)
    {
        int clamped = Math.Max(1, targetPhysicalWidth);
        foreach (int bucket in WidthBuckets)
        {
            if (clamped <= bucket)
            {
                return bucket;
            }
        }

        return WidthBuckets[^1];
    }

    private static (string CacheKey, string? HigherQualityCacheKey) BuildCacheKeys(
        Uri uri,
        int bucketWidth
    )
    {
        string path = uri.AbsolutePath;
        if (IsByteImageCdnHost(uri.Host))
        {
            Match match = PureResizeTemplateRegex().Match(path);
            if (match.Success)
            {
                string basePath = path[..match.Index];
                int templateWidth =
                    match.Groups[1].Success
                    && int.TryParse(match.Groups[1].ValueSpan, out int parsed)
                        ? parsed
                        : 0;

                string fullQualityKey = HashKey($"cdn:{basePath}", bucketWidth);

                // 模板宽度明确小于目标分桶时单独落键，避免小图写入高分桶槽位导致后续变糊
                if (templateWidth > 0 && templateWidth < bucketWidth)
                {
                    return (
                        HashKey($"cdn:{basePath}~w{templateWidth}", bucketWidth),
                        fullQualityKey
                    );
                }

                return (fullQualityKey, null);
            }

            return (HashKey($"cdn:{path}", bucketWidth), null);
        }

        return (HashKey($"{uri.Scheme}://{uri.Authority}{path}", bucketWidth), null);
    }

    private static string HashKey(string normalized, int bucketWidth)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(normalized), hash);
        string hex = Convert.ToHexStringLower(hash[..16]);
        return $"{hex}_{bucketWidth}";
    }

    private static bool IsByteImageCdnHost(string host) =>
        host.EndsWith(".fqnovelpic.com", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "fqnovelpic.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".byteimg.com", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "byteimg.com", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(
        @"~tplv-(?:[a-z0-9]+-superreso-aifit|shrink|[a-z0-9]+-superreso-double-rz|noop|[a-z0-9]+-jpeg)(?::(\d+):0)?\.[a-z0-9]+$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex PureResizeTemplateRegex();

    private string GetFinalFilePath(string cacheKey) =>
        Path.Combine(_pathService.ImageCacheFolderPath, $"{cacheKey}.jpg");

    private sealed class InFlightEntry
    {
        public CancellationTokenSource Cts { get; } = new();
        public Task<Uri?> WorkTask { get; set; } = Task.FromResult<Uri?>(null);
        public int WaiterCount { get; set; }
        public bool Completed { get; set; }
    }

    private sealed class CacheIndexEntry(string key, string filePath)
    {
        public string Key { get; } = key;
        public string FilePath { get; set; } = filePath;
    }
}

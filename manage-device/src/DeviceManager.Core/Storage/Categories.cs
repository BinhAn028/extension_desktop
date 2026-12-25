namespace DeviceManager.Core.Storage;

public enum Category : byte { Image, Video, Audio, Document, Archive, Installer, Code, Log, Other, NoExtension, Unknown }

/// <summary>Phân loại chỉ theo tên tệp, không mở nội dung (STO-04).</summary>
public static class Categories
{
    private static readonly Dictionary<string, Category> ByExtension = Build(
        (Category.Image, "jpg jpeg png gif bmp tif tiff webp heic heif avif svg ico raw cr2 cr3 nef arw dng psd ai xcf"),
        (Category.Video, "mp4 mkv mov avi wmv webm m4v flv mpg mpeg 3gp mts m2ts vob ogv"),
        (Category.Audio, "mp3 wav flac aac m4a ogg opus wma aiff mid midi amr"),
        (Category.Document, "pdf doc docx xls xlsx xlsm ppt pptx odt ods odp rtf txt md csv tsv epub mobi pages numbers key one"),
        (Category.Archive, "zip rar 7z tar gz tgz bz2 xz zst cab lz4 lzma"),
        (Category.Installer, "msi msix msixbundle appx appxbundle msp msu apk aab ipa dmg pkg deb rpm iso"),
        (Category.Code, "cs vb fs c h cpp hpp cc java kt kts swift m mm py js mjs ts tsx jsx go rs rb php sh ps1 bat cmd sql html htm css scss less xml json yaml yml toml ini cfg gradle csproj sln vue svelte lua r dart ipynb"),
        (Category.Log, "log etl evtx trace dmp mdmp hdmp"),
        (Category.Other, "exe dll sys ocx drv so dylib lib obj o pdb bin dat db sqlite sqlite3 mdb accdb pst ost vhd vhdx vmdk vdi qcow2 ttf otf woff woff2 tmp bak old lnk url class jar pyc whl nupkg pak wim esd cache idx pack node wasm map"));

    public static string Extension(string name)
    {
        var dot = name.LastIndexOf('.');
        // ".gitignore" là tên tệp, không phải phần mở rộng.
        return dot <= 0 || dot == name.Length - 1 ? "" : name[dot..].ToLowerInvariant();
    }

    public static Category Classify(string name, string extension)
    {
        if (extension.Length == 0) return Category.NoExtension;
        if (extension == ".exe" && !name.Contains("uninst", StringComparison.OrdinalIgnoreCase) && (name.Contains("setup", StringComparison.OrdinalIgnoreCase) || name.Contains("install", StringComparison.OrdinalIgnoreCase)))
            return Category.Installer;
        return ByExtension.GetValueOrDefault(extension, Category.Unknown);
    }

    public static string ToLabel(this Category category) => category switch
    {
        Category.Image => "Ảnh",
        Category.Video => "Video",
        Category.Audio => "Âm thanh",
        Category.Document => "Tài liệu",
        Category.Archive => "Tệp nén",
        Category.Installer => "Bộ cài",
        Category.Code => "Mã nguồn",
        Category.Log => "Nhật ký",
        Category.Other => "Khác",
        Category.NoExtension => "Không phần mở rộng",
        _ => "Chưa xác định",
    };

    private static Dictionary<string, Category> Build(params (Category Category, string Extensions)[] groups) =>
        groups.SelectMany(g => g.Extensions.Split(' ').Select(e => ("." + e, g.Category))).ToDictionary(p => p.Item1, p => p.Category);
}

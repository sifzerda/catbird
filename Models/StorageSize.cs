namespace Catbird.Models;

public static class StorageSize
{
    public static string Format(long bytes, bool useTiB = true) => bytes switch
    {
        >= 1099511627776L when useTiB => $"{bytes / 1099511627776d:N2} TiB",
        >= 1073741824L => $"{bytes / 1073741824d:N2} GiB",
        >= 1048576L => $"{bytes / 1048576d:N2} MiB",
        >= 1024L => $"{bytes / 1024d:N2} KiB",
        _ => $"{bytes} B"
    };
}

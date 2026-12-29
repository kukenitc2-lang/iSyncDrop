using iSyncDrop.Services;
namespace iSyncDrop.Models;

public sealed record VideoPreset(string Ratio = "iOS", string Fit = "blur", bool Gpu = false, bool Light = false)
{
    public (int W, int H)? Size => Ratio switch
    {
        "iOS" => null,
        "9:16" => (1080, 1920),
        "16:9" => (1920, 1080),
        "4:5" => (1080, 1350),
        "1:1" => (1080, 1080),
        _ => throw new ArgumentException(Loc.T("be.invalidRatio"))
    };
}

using System.Text.Json;
using RingToneMeNow.Core;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string results = Path.Combine(root, "TestResults", "WaveformViewport");
Directory.CreateDirectory(results);
var checks = new List<object>(); bool passed = true;
void Check(bool value, string name)
{
    checks.Add(new { name, passed = value }); passed &= value;
    Console.WriteLine((value ? "PASS " : "FAIL ") + name);
}
bool Is(WaveformViewport view, int start, int end) => view.StartFrame == start && view.EndFrame == end;
bool Throws(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }

try
{
    const int total = 100000;
    var full = WaveformViewport.Full(total);
    Check(Is(full, 0, total), "Show all spans the full source");
    var centered = full.Zoom(50000, 2, total);
    Check(Is(centered, 25000, 75000) && Is(full, 0, total), "Center zoom halves visible duration without mutating the original view");
    var quarter = full.Zoom(25000, 2, total);
    Check(Is(quarter, 12500, 62500) && quarter.FrameAt(350, 100, 1000) == 25000,
        "Zoom preserves the absolute source frame under a quarter-position pointer");
    Check(Is(centered.Zoom(50000, .5, total), 0, total), "Zoom out restores the full source");
    Check(Is(new WaveformViewport(0, 1000).Zoom(500, .2, total), 0, 5000),
        "Zoom out at the source beginning shifts only enough to stay in bounds");
    Check(Is(new WaveformViewport(99000, 100000).Zoom(99500, .2, total), 95000, 100000),
        "Zoom out at the source end clamps without shrinking");
    Check(Is(centered.Pan(10000, total), 35000, 85000), "Panning preserves visible duration");
    Check(Is(centered.Pan(long.MinValue, total), 0, 50000) && Is(centered.Pan(long.MaxValue, total), 50000, total),
        "Panning clamps safely for extreme positive and negative offsets");
    var deep = full;
    for (int i = 0; i < 100; i++) deep = deep.Zoom(50000, 2, total);
    Check(Is(deep, 49968, 50032), "Repeated zoom reaches a 64-frame sample neighborhood");
    Check(Is(deep.Zoom(50000, double.MaxValue, total), 49968, 50032) &&
        Is(deep.Zoom(50000, double.Epsilon, total), 0, total), "Extreme finite factors retain valid duration limits");
    Check(Is(WaveformViewport.Full(3).Zoom(1, 1000, 3), 0, 3) &&
        Is(WaveformViewport.Full(1).Zoom(0, .01, 1), 0, 1), "Sub-64-frame and single-frame sources stay fully visible");
    Check(Is(WaveformViewport.FitSelection(10000, 15000, total), 10000, 15000),
        "Fit selection reveals exactly the selected interval");
    Check(Is(WaveformViewport.FitSelection(100, 110, total), 73, 137) &&
        Is(WaveformViewport.FitSelection(0, 1, total), 0, 64) &&
        Is(WaveformViewport.FitSelection(total - 1, total, total), total - 64, total),
        "Fit selection pads tiny intervals while preserving source boundaries");
    Check(centered.FrameAt(-100, 100, 1000) == 25000 && centered.FrameAt(2000, 100, 1000) == 75000 &&
        centered.FrameAt(600, 100, 1000) == 50000, "Pointer mapping produces absolute source frames and clamps off-view movement");
    Check(centered.XAt(0, 100, 1000) == -400 && centered.XAt(100000, 100, 1000) == 1600,
        "Off-view selection endpoints map outside the drawn region for clipping");
    bool roundTrips = true;
    foreach (var view in new[] { full, centered, quarter, deep, new WaveformViewport(int.MaxValue - 64, int.MaxValue) })
        foreach (var geometry in new[] { (Left: 0d, Width: 1000d), (Left: 366d, Width: 858d), (Left: 244.5d, Width: 572.25d) })
            for (int step = 0; step <= 100; step++)
            {
                int frame = view.StartFrame + (int)((long)view.LengthFrames * step / 100);
                roundTrips &= view.FrameAt(view.XAt(frame, geometry.Left, geometry.Width), geometry.Left, geometry.Width) == frame;
            }
    Check(roundTrips, "Absolute frame-coordinate round trips remain exact at deep zoom and different window scales");
    var selection = WaveformSelection.Create(centered.FrameAt(300, 100, 1000), centered.FrameAt(500, 100, 1000), total, 1000);
    Check(selection.StartFrame == 35000 && selection.EndFrame == 45000 &&
        centered.XAt(selection.StartFrame, 100, 1000) == 300 && centered.XAt(selection.EndFrame, 100, 1000) == 500,
        "Drawing inside a zoomed viewport selects absolute source audio rather than view-relative frames");
    var resized = WaveformSelection.ResizeStart(selection, centered.FrameAt(400, 100, 1000), total, 1000);
    Check(resized.StartFrame == 40000 && resized.EndFrame == 45000,
        "A zoomed edge edit updates its absolute source endpoint and preserves the opposite edge");
    var huge = WaveformViewport.Full(int.MaxValue).Zoom(int.MaxValue / 2, 2, int.MaxValue);
    Check(huge.StartFrame >= 0 && huge.EndFrame <= int.MaxValue && huge.LengthFrames == 1073741824 &&
        huge.Pan(long.MaxValue, int.MaxValue).EndFrame == int.MaxValue,
        "Large sources zoom and pan without integer overflow");
    Check(Throws(() => WaveformViewport.Full(0)) && Throws(() => new WaveformViewport(1, 1)) &&
        Throws(() => WaveformViewport.FitSelection(0, 100001, total)) && Throws(() => default(WaveformViewport).Pan(0, total)) &&
        Throws(() => new WaveformViewport(0, total).Zoom(1, 2, total - 1)), "Invalid sources and stale viewports fail explicitly");
    Check(Throws(() => full.Zoom(0, 0, total)) && Throws(() => full.Zoom(0, -1, total)) &&
        Throws(() => full.Zoom(0, double.NaN, total)) && Throws(() => full.Zoom(0, double.PositiveInfinity, total)) &&
        Throws(() => full.FrameAt(0, 0, 0)) && Throws(() => full.FrameAt(double.NaN, 0, 10)) &&
        Throws(() => full.XAt(0, double.PositiveInfinity, 10)), "Invalid zoom factors and UI geometry fail explicitly");
}
catch (Exception ex) { Check(false, ex.ToString()); }
File.WriteAllText(Path.Combine(results, "report.json"), JsonSerializer.Serialize(new { passed, checks }, new JsonSerializerOptions { WriteIndented = true }));
return passed ? 0 : 1;

using System.Drawing;
using System.Reflection;
using HopFolder;

string? expectedRuntime = Environment.GetEnvironmentVariable("HOPFOLDER_EXPECT_RUNTIME");
if (expectedRuntime is not null)
{
    string formsVersion = typeof(Form).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
    string formsRelease = formsVersion.Split(new[] { '+', '-' })[0];
    bool runtimeMatches = Version.TryParse(expectedRuntime, out var expectedVersion) && Environment.Version == expectedVersion;
    bool formsMatches = formsRelease == expectedRuntime;
    Console.WriteLine($"RUNTIME expected={expectedRuntime}; NETCore={Environment.Version}; WindowsForms={formsVersion}");
    if (!runtimeMatches || !formsMatches)
    {
        Console.Error.WriteLine($"FAIL expected runtime: NETCore={runtimeMatches}; WindowsForms={formsMatches}");
        return 2;
    }
    Console.WriteLine("PASS expected NETCore and WindowsForms runtime patch");
}

if (args.Length > 0)
{
    int outcome = 1;
    var thread = new Thread(() => outcome = LiveHarness.Run(args));
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start(); thread.Join();
    return outcome;
}

int failed = 0, passed = 0;
string unitProfile = Path.Combine(Path.GetTempPath(), "HopFolder-unit-profile-" + Guid.NewGuid().ToString("N"));
if (!ProfilePaths.Select(new(unitProfile, true, false), out var unitProfileError)) throw new Exception(unitProfileError);
void Check(string name, Func<bool> test)
{
    try
    {
        if (!test()) throw new Exception("Expected invariant was not satisfied");
        Console.WriteLine($"PASS {name}"); passed++;
    }
    catch (Exception e) { Console.WriteLine($"FAIL {name}: {e.Message}"); failed++; }
}
void CoreTests(Action<string, Func<bool>> check)
{
    check("self token elevation can be inspected", () => PrivilegePolicy.TryIsElevated((uint)Environment.ProcessId, out _));
    check("invalid process identity is rejected", () => !PrivilegePolicy.TryIsElevated(0, out _));
    bool Normalizes(string input, string expected) => CoreRules.TryNormalizePath(input, out var p) && p == expected;
    check("literal Turkish path and percent signs survive", () => Normalizes(@"D:\İşler\Çınar #1 %20", @"D:\İşler\Çınar #1 %20"));
    check("file URI is decoded exactly once", () => Normalizes("file:///D:/%C4%B0%C5%9Fler/100%25%20%232/%2520", @"D:\İşler\100% #2\%20"));
    check("drive root stays absolute", () => Normalizes(@"C:\", @"C:\"));
    check("UNC share survives", () => Normalizes(@"\\server\share\Folder", @"\\server\share\Folder"));
    check("UNC file URI retains server", () => Normalizes("file://server/share/Two%20Words", @"\\server\share\Two Words"));
    foreach (var bad in new string?[] { null, "", "shell:Downloads", "::{GUID}", "https://example.com/folder", "relative", @"C:relative", @"\rooted", @"\\.\pipe\x", @"\\?\GLOBALROOT\Device", @"\\server", "D:\\bad\npath", @"C:\NUL", @"D:\Klasör\..\NUL" })
    {
        var input = bad;
        check($"reject unsupported path {input}", () => !CoreRules.TryNormalizePath(input, out _));
    }
    check("bar sits below normal dialog", () => {
        var d = new Rectangle(100,100,1000,700); var w = new Rectangle(0,0,1920,1040);
        var b = CoreRules.PlaceBar(d,w,96,390,390); return w.Contains(b) && b.Top >= d.Bottom && b.Size == new Size(390,40) && b.Left - d.Left == d.Right - b.Right;
    });
    check("bar moves above near lower edge", () => {
        var d = new Rectangle(100,360,1000,660); var w = new Rectangle(0,0,1920,1040);
        var b = CoreRules.PlaceBar(d,w,96,390,390); return w.Contains(b) && b.Bottom <= d.Top && b.Size == new Size(390,40);
    });
    check("negative-coordinate monitor stays bounded", () => {
        var d = new Rectangle(-1800,200,1000,650); var w = new Rectangle(-1920,0,1920,1040);
        var b = CoreRules.PlaceBar(d,w,144,CoreRules.BarLimit(d,w,144),CoreRules.BarLimit(d,w,144)); return w.Contains(b) && b.Width == 750;
    });
    check("narrow work area does not overflow", () => {
        var w = new Rectangle(-300,40,320,500); var d = new Rectangle(-300,40,320,500);
        var b = CoreRules.PlaceBar(d,w,192,CoreRules.BarLimit(d,w,192),CoreRules.BarLimit(d,w,192)); return w.Contains(b) && b.Width > 0 && b.Height > 0;
    });
    check("row is never wider than 500 or than its dialog", () => {
        var w = new Rectangle(0,0,1920,1040);
        return CoreRules.BarLimit(new(0,0,1000,700),w,96) == 500 && CoreRules.BarLimit(new(0,0,420,300),w,96) == 420 &&
            CoreRules.BarLimit(new(0,0,100,100),w,96) == 240 && CoreRules.BarLimit(new(0,0,1000,700),w,144) == 750;
    });
    check("a button added at the end does not move the left edge", () => {
        var d = new Rectangle(100,100,1000,700); var w = new Rectangle(0,0,1920,1040);
        return CoreRules.PlaceBar(d,w,96,390,390).Left == CoreRules.PlaceBar(d,w,96,390,495).Left && CoreRules.PlaceBar(d,w,96,390,340).Left == CoreRules.PlaceBar(d,w,96,390,390).Left;
    });
}
// Without a filter every group runs. The filter lets independent groups run as parallel
// processes: HOPFOLDER_TEST_GROUPS=FeatureTests,NativeUiTests
var groups = new (string Name, Action<Action<string, Func<bool>>> Run)[]
{
    ("CoreTests", CoreTests), ("FeatureTests", FeatureTests.Run), ("FirstRunTests", FirstRunTests.Run), ("UpdateTests", UpdateTests.Run), ("StartupTests", StartupTests.Run), ("InteractionTests", InteractionTests.Run),
    ("PreferencesTests", PreferencesTests.Run), ("FavoriteTests", FavoriteTests.Run), ("DialogTests", DialogTests.Run), ("RowTests", RowTests.Run), ("AutoSwitchTests", AutoSwitchTests.Run), ("FolderRequestTests", FolderRequestTests.Run), ("RefreshPolicyTests", RefreshPolicyTests.Run),
    ("NativeUiTests", NativeUiTests.Run), ("LocalizationTests", LocalizationTests.Run), ("ReliabilityTests", ReliabilityTests.Run)
};
string[]? wanted = Environment.GetEnvironmentVariable("HOPFOLDER_TEST_GROUPS")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
if (wanted?.Except(groups.Select(g => g.Name)).ToArray() is { Length: > 0 } unknown) throw new Exception("Unknown test group: " + string.Join(", ", unknown));
foreach (var group in groups) if (wanted is null || wanted.Contains(group.Name)) group.Run(Check);
Console.WriteLine($"RESULT {passed} passed, {failed} failed");
Directory.Delete(unitProfile, true);
return failed == 0 ? 0 : 1;

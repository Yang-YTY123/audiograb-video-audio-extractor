using System.Globalization;
using System.Text.Json;
using AudioGrab.Core;
using AudioGrab.Localization;

string repoRoot = FindRepoRoot();
string? resolvedFfmpeg = FfmpegLocator.Resolve();
if (string.IsNullOrWhiteSpace(resolvedFfmpeg))
{
    string localFfmpeg = Path.Combine(repoRoot, "ffmpeg", "ffmpeg.exe");
    if (File.Exists(localFfmpeg))
    {
        resolvedFfmpeg = localFfmpeg;
    }
}

if (string.IsNullOrWhiteSpace(resolvedFfmpeg))
{
    Console.Error.WriteLine(
        "FFmpeg was not found. Put ffmpeg.exe under ffmpeg\\, set AUDIOGRAB_FFMPEG, or add FFmpeg to PATH.");
    return 2;
}

string ffmpeg = resolvedFfmpeg;
string sample = Path.Combine(repoRoot, "testdata", "sample10s.mp4");
string videoOnly = Path.Combine(repoRoot, "testdata", "video_only.avi");
string outputDirectory = Path.Combine(Path.GetTempPath(), "AudioGrabTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(outputDirectory);
int failures = 0;

void Check(bool condition, string name, string? detail = null)
{
    if (condition)
    {
        Console.WriteLine("PASS " + name + (detail is null ? "" : " — " + detail));
    }
    else
    {
        failures++;
        Console.WriteLine("FAIL " + name + (detail is null ? "" : " — " + detail));
    }
}

static bool Near(double actual, double expected, double tolerance = 0.25)
{
    return Math.Abs(actual - expected) <= tolerance;
}

static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

Console.WriteLine("== Probe ==");
MediaInfo info = await MediaProbe.ProbeAsync(ffmpeg, sample, CancellationToken.None);
Check(info.HasVideo && info.HasAudio, "sample has video and audio");
Check(Near(info.DurationSeconds, 10.0), "sample duration", Format(info.DurationSeconds));
Check(info.VideoCodec.Equals("h264", StringComparison.OrdinalIgnoreCase), "sample video codec", info.VideoCodec);
Check(info.AudioCodec.Equals("aac", StringComparison.OrdinalIgnoreCase), "sample audio codec", info.AudioCodec);

Console.WriteLine("== Full extraction ==");
var progressValues = new List<double>();
string wholeOutput = Path.Combine(outputDirectory, "whole.mp3");
if (File.Exists(wholeOutput))
{
    File.Delete(wholeOutput);
}

AudioExtractionResult wholeResult = await AudioExtractor.ExtractAsync(
    ffmpeg, sample, wholeOutput, null, new SyncProgress(progressValues.Add), CancellationToken.None);
Check(File.Exists(wholeOutput), "whole mp3 exists", wholeResult.OutputPath);
MediaInfo wholeInfo = await MediaProbe.ProbeAsync(ffmpeg, wholeOutput, CancellationToken.None);
Check(wholeInfo.HasAudio && !wholeInfo.HasVideo, "whole mp3 has audio only");
Check(Near(wholeInfo.DurationSeconds, 10.0), "whole mp3 duration", Format(wholeInfo.DurationSeconds));
Check(progressValues.Count > 0 && Near(progressValues[^1], 100, 0.001), "progress reaches 100", progressValues.Count.ToString(CultureInfo.InvariantCulture));
Check(Directory.EnumerateFiles(outputDirectory, "~ag_*").ToArray().Length == 0, "no partial files remain");

Console.WriteLine("== Split / delete / concat (ABCDE minus B and D) ==");
TrimProject project = TrimProject.Create(info.DurationSeconds);
foreach (double t in new[] { 2.0, 4.0, 6.0, 8.0 })
{
    bool split = project.TrySplitAt(t, out _, out LocalizedText? splitError);
    Check(split, "split at " + Format(t), splitError?.Resolve() ?? project.Count.ToString(CultureInfo.InvariantCulture));
}

Check(project.Count == 5, "five segments after splits", project.Count.ToString(CultureInfo.InvariantCulture));
Check(project.DeleteSegments(new[] { 1, 3 }), "delete B and D");
Check(project.Count == 3, "three segments remain", project.Count.ToString(CultureInfo.InvariantCulture));
List<TimeSegment>? keptSegments = project.GetConfirmedSegments();
Check(keptSegments is not null && keptSegments.Count == 3, "confirmed segments count", keptSegments?.Count.ToString(CultureInfo.InvariantCulture));
Check(keptSegments is not null &&
      keptSegments[0] == new TimeSegment(0, 2) &&
      keptSegments[1] == new TimeSegment(4, 6) &&
      keptSegments[2] == new TimeSegment(8, 10),
    "kept segments preserve order A, C, E",
    keptSegments is null ? "null" : string.Join("; ", keptSegments));
Check(Near(project.TotalDuration, 6.0, 0.001), "project total duration", Format(project.TotalDuration));

string trimmedOutput = Path.Combine(outputDirectory, "trimmed_ace.mp3");
if (File.Exists(trimmedOutput))
{
    File.Delete(trimmedOutput);
}

AudioExtractionResult trimmedResult = await AudioExtractor.ExtractAsync(
    ffmpeg, sample, trimmedOutput, keptSegments, null, CancellationToken.None);
MediaInfo trimmedInfo = await MediaProbe.ProbeAsync(ffmpeg, trimmedOutput, CancellationToken.None);
Check(File.Exists(trimmedOutput), "trimmed mp3 exists", trimmedResult.OutputPath);
Check(Near(trimmedInfo.DurationSeconds, 6.0), "trimmed mp3 duration is A+C+E", Format(trimmedInfo.DurationSeconds));

Console.WriteLine("== Head / tail trim ==");
TrimProject headTail = TrimProject.Create(info.DurationSeconds);
Check(headTail.TrimStartTo(1.0), "trim head to 1s");
Check(headTail.TrimEndTo(9.0), "trim tail to 9s");
List<TimeSegment>? headTailSegments = headTail.GetConfirmedSegments();
Check(headTailSegments is not null && headTailSegments.Count == 1 &&
      headTailSegments[0] == new TimeSegment(1, 9),
    "head/tail confirmed segment",
    headTailSegments is null ? "null" : string.Join("; ", headTailSegments));
string headTailOutput = Path.Combine(outputDirectory, "trimmed_head_tail.mp3");
if (File.Exists(headTailOutput))
{
    File.Delete(headTailOutput);
}

await AudioExtractor.ExtractAsync(ffmpeg, sample, headTailOutput, headTailSegments, null, CancellationToken.None);
MediaInfo headTailInfo = await MediaProbe.ProbeAsync(ffmpeg, headTailOutput, CancellationToken.None);
Check(Near(headTailInfo.DurationSeconds, 8.0), "head/tail mp3 duration", Format(headTailInfo.DurationSeconds));

Console.WriteLine("== Restore saved trim state ==");
TrimProject restored = TrimProject.Create(info.DurationSeconds, keptSegments);
Check(restored.Count == 3, "restored project count", restored.Count.ToString(CultureInfo.InvariantCulture));
Check(Near(restored.TotalDuration, 6.0, 0.001), "restored project duration", Format(restored.TotalDuration));

Console.WriteLine("== Invalid split boundary ==");
TrimProject single = TrimProject.Create(10.0);
Check(!single.TrySplitAt(0.05, out _, out LocalizedText? tooClose) && tooClose is not null, "reject split within 0.1s of head", tooClose?.Resolve());
Check(!single.TrySplitAt(9.98, out _, out LocalizedText? tooCloseTail) && tooCloseTail is not null, "reject split within 0.1s of tail", tooCloseTail?.Resolve());

Console.WriteLine("== Error handling ==");
MediaInfo videoOnlyInfo = await MediaProbe.ProbeAsync(ffmpeg, videoOnly, CancellationToken.None);
Check(videoOnlyInfo.HasVideo && !videoOnlyInfo.HasAudio, "video-only sample has no audio");
bool noAudioRejected = false;
LocalizedText? noAudioError = null;
try
{
    await AudioExtractor.ExtractAsync(ffmpeg, videoOnly, Path.Combine(outputDirectory, "video_only.mp3"), null, null, CancellationToken.None);
}
catch (AudioExtractionException ex)
{
    noAudioRejected = true;
    noAudioError = ex.LocalizedMessage;
}

Check(noAudioRejected && noAudioError?.Key == "Error.NoAudioTrack", "no-audio failure is explained", noAudioError?.Resolve() ?? "");
Check(!File.Exists(Path.Combine(outputDirectory, "video_only.mp3")), "failed task leaves no output file");

Console.WriteLine("== Preview ==");
var previewService = new PreviewService(ffmpeg);
PreviewResult directPreview = await previewService.PrepareAsync(sample, info, CancellationToken.None);
Check(!directPreview.IsTemporary && string.Equals(directPreview.Path, sample, StringComparison.OrdinalIgnoreCase), "h264 mp4 plays directly");
PreviewResult proxyPreview = await previewService.PrepareAsync(videoOnly, videoOnlyInfo, CancellationToken.None);
Check(proxyPreview.IsTemporary && File.Exists(proxyPreview.Path), "mpeg4 avi gets a proxy", proxyPreview.Path);
PreviewService.TryDelete(proxyPreview.Path);
Check(!File.Exists(proxyPreview.Path), "proxy preview cleaned up");

Console.WriteLine("== Localization ==");
Dictionary<string, string> chineseCatalog = LoadCatalog(Loc.Chinese);
Dictionary<string, string> englishCatalog = LoadCatalog(Loc.English);
string[] missingInEnglish = chineseCatalog.Keys.Except(englishCatalog.Keys).OrderBy(key => key).ToArray();
string[] missingInChinese = englishCatalog.Keys.Except(chineseCatalog.Keys).OrderBy(key => key).ToArray();
Check(chineseCatalog.Count > 100 && englishCatalog.Count == chineseCatalog.Count,
    "both catalogs load with the same number of keys",
    $"{chineseCatalog.Count} / {englishCatalog.Count}");
Check(missingInEnglish.Length == 0 && missingInChinese.Length == 0,
    "catalog keys match",
    $"missing in en: {string.Join(", ", missingInEnglish)}; missing in zh: {string.Join(", ", missingInChinese)}");
Check(Loc.T("Test.Missing.Key") == "Test.Missing.Key", "unknown key falls back to the key text");
Check(Loc.T("Main.Message.AddedMany").Contains("{0}", StringComparison.Ordinal), "message with missing arguments stays visible");

foreach (string cultureName in new[] { "zh-CN", "zh-SG", "zh-TW", "zh-HK", "zh-MO", "zh-Hant" })
{
    Check(Loc.DetectFromCulture(CultureInfo.GetCultureInfo(cultureName)) == Loc.Chinese,
        cultureName + " maps to Chinese");
}

foreach (string cultureName in new[] { "en-US", "ja-JP", "de-DE", "fr-FR" })
{
    Check(Loc.DetectFromCulture(CultureInfo.GetCultureInfo(cultureName)) == Loc.English,
        cultureName + " maps to English");
}

Check(Loc.TryNormalizeLanguage("zh-Hant", out string normalizedChinese) && normalizedChinese == Loc.Chinese,
    "stored Chinese variants normalize to zh-Hans", normalizedChinese);
Check(Loc.TryNormalizeLanguage("en-GB", out string normalizedEnglish) && normalizedEnglish == Loc.English,
    "stored English variants normalize to en", normalizedEnglish);
Check(!Loc.TryNormalizeLanguage("fr-FR", out _), "unsupported stored language is rejected");

string originalLanguage = Loc.Language;
Loc.SetLanguage(Loc.Chinese);
int languageEvents = 0;
EventHandler languageHandler = (_, _) => languageEvents++;
Loc.LanguageChanged += languageHandler;
Loc.SetLanguage(Loc.English);
string switchLabelFromEnglish = Loc.T("Language.Switch");
Loc.SetLanguage(Loc.Chinese);
string switchLabelFromChinese = Loc.T("Language.Switch");
Loc.LanguageChanged -= languageHandler;
Check(languageEvents == 2, "language switches raise change events", languageEvents.ToString(CultureInfo.InvariantCulture));
Check(switchLabelFromEnglish == "切换为中文", "English UI shows the Chinese target label", switchLabelFromEnglish);
Check(switchLabelFromChinese == "Switch to English", "Chinese UI shows the English target label", switchLabelFromChinese);

Loc.SetLanguage(Loc.English);
LocalizedText dynamicError = Loc.Message("Error.NoAudioTrack");
string englishError = dynamicError.Resolve();
Loc.SetLanguage(Loc.Chinese);
string chineseError = dynamicError.Resolve();
Check(englishError.Length > 0 && chineseError.Length > 0 && englishError != chineseError,
    "stored messages re-resolve after a language switch",
    englishError + " | " + chineseError);

string? previousSettingsDirectory = Environment.GetEnvironmentVariable("AUDIOGRAB_SETTINGS_DIR");
string testSettingsDirectory = Path.Combine(
    Path.GetTempPath(), "AudioGrabLanguageTests-" + Guid.NewGuid().ToString("N"));
Environment.SetEnvironmentVariable("AUDIOGRAB_SETTINGS_DIR", testSettingsDirectory);
try
{
    var firstSettings = new AppSettings();
    Loc.Initialize(firstSettings);
    string detected = Loc.DetectSystemLanguage();
    Check(firstSettings.Language == detected && Loc.Language == detected,
        "first run follows the system display language", detected);
    Check(File.Exists(AppSettings.SettingsFilePath), "first-run language is persisted immediately");

    AppSettings reloaded = AppSettings.Load();
    Check(reloaded.Language == detected, "the persisted language reloads", reloaded.Language);

    string opposite = detected == Loc.Chinese ? Loc.English : Loc.Chinese;
    Check(Loc.SetLanguage(opposite, firstSettings) && firstSettings.Language == opposite,
        "a manual language choice is saved", opposite);
    AppSettings afterManualChoice = AppSettings.Load();
    Loc.Initialize(afterManualChoice);
    Check(Loc.Language == opposite,
        "later launches keep the last chosen language even when it differs from the system language",
        Loc.Language);

    File.Delete(AppSettings.SettingsFilePath);
    var afterConfigDeletion = new AppSettings();
    Loc.Initialize(afterConfigDeletion);
    Check(afterConfigDeletion.Language == detected && Loc.Language == detected,
        "deleting the configuration makes the next launch detect the system language again",
        Loc.Language);
}
finally
{
    Environment.SetEnvironmentVariable("AUDIOGRAB_SETTINGS_DIR", previousSettingsDirectory);
    Loc.SetLanguage(originalLanguage);
    try
    {
        if (Directory.Exists(testSettingsDirectory))
        {
            Directory.Delete(testSettingsDirectory, recursive: true);
        }
    }
    catch
    {
    }
}

try
{
    Directory.Delete(outputDirectory, recursive: true);
}
catch
{
}

Console.WriteLine();
Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : $"{failures} TEST(S) FAILED");
return failures == 0 ? 0 : 1;

static string FindRepoRoot()
{
    foreach (string start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
    {
        DirectoryInfo? directory = new(start);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "testdata")) &&
                Directory.Exists(Path.Combine(directory.FullName, "src", "AudioGrab")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }
    }

    throw new InvalidOperationException("Run the tests from a checkout of the AudioGrab repository.");
}

static Dictionary<string, string> LoadCatalog(string language)
{
    using Stream? stream = typeof(Loc).Assembly.GetManifestResourceStream(
        "AudioGrab.Localization.Strings." + language + ".json");
    if (stream is null)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal);
    }

    return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ??
           new Dictionary<string, string>(StringComparer.Ordinal);
}

sealed class SyncProgress(Action<double> report) : IProgress<double>
{
    public void Report(double value) => report(value);
}

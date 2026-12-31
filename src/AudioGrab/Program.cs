using AudioGrab.Core;
using AudioGrab.Localization;
using AudioGrab.UI;

namespace AudioGrab;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont);

        AppSettings settings = AppSettings.Load();
        Loc.Initialize(settings);

        string? ffmpeg = FfmpegLocator.Resolve();
        if (ffmpeg is null)
        {
            MessageDialog.ShowError(null, Loc.T("Error.Ffmpeg.NotFoundDialog"));
            return;
        }

        Application.Run(new MainForm(ffmpeg, settings, args));
    }
}

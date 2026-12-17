using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("Checks")]
namespace RuneshapeLens;
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args is ["--verify-bundle"])
        {
            Environment.ExitCode = VerifyBundle();
            return;
        }
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\RuneshapeLens.Show", out bool first);
        if (!first)
        {
            wake.Set();
            return;
        }
        bool minimized = args.Contains("--tray");
        using var dashboard = new Dashboard(minimized);
        if (args.FirstOrDefault(File.Exists) is string image)
            dashboard.Shown += (_, _) => dashboard.OpenScreenshot(image);
        using var timer = new System.Windows.Forms.Timer { Interval = 400 };
        timer.Tick += (_, _) => { if (wake.WaitOne(0)) dashboard.RestoreWindow(); };
        timer.Start();
        if (minimized) dashboard.WindowState = FormWindowState.Minimized;
        Application.Run(dashboard);
    }

    // Run before single-instance activation. This test never opens the game,
    // fetches prices or reads the desktop.
    private static int VerifyBundle()
    {
        try
        {
            if (!BundledOcr.Available || typeof(Program).Assembly.GetManifestResourceInfo("Notices.txt") == null)
                return 2;
            using var sheet = new Bitmap(600, Panel.Pitch);
            using (var graphics = Graphics.FromImage(sheet))
            using (var font = Palette.Face(38, true))
            {
                graphics.Clear(Color.White);
                graphics.DrawString("3x Exalted Orb", font, Brushes.Black, 18, 18);
            }
            if (!BundledOcr.Read(sheet).Contains("Exalted", StringComparison.OrdinalIgnoreCase)) return 3;
            var read = new Matcher([]).Parse("3x Exalted Orb");
            if (!Matcher.Recipe(read).SequenceEqual(["Adaptive", "Moon", "Soul", "Cyclonic"])) return 4;
            return Expeditions.All.Length == 24 ? 0 : 5;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); return 1; }
    }
}

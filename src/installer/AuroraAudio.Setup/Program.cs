using System.Runtime.InteropServices;
using System.Text;

namespace AuroraAudio.Setup;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleProcessList(uint[] processList, uint processCount);

    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Encoding is best-effort when output is redirected or unavailable.
        }

        var options = SetupOptions.Parse(args, out var error);
        if (error != null)
        {
            Console.Error.WriteLine($"[GAGAL] {error}");
            Console.Error.WriteLine("Gunakan --help untuk daftar opsi.");
            PauseIfDoubleClicked(options);
            return 1;
        }
        if (options.Help)
        {
            SetupOptions.PrintHelp();
            return 0;
        }

        int exitCode;
        try
        {
            exitCode = options.Uninstall
                ? InstallerEngine.Uninstall(options)
                : InstallerEngine.Install(options);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[GAGAL] Kesalahan tak terduga: {ex.Message}");
            exitCode = 1;
        }

        PauseIfDoubleClicked(options);
        return exitCode;
    }

    /// <summary>Keeps the console window open after a double-click launch so the result stays readable.</summary>
    private static void PauseIfDoubleClicked(SetupOptions options)
    {
        if (options.Silent) return;
        try
        {
            var list = new uint[4];
            // Explorer double-click starts the console with only this process attached.
            if (GetConsoleProcessList(list, (uint)list.Length) > 1) return;
            Console.WriteLine();
            Console.WriteLine("Tekan Enter untuk menutup...");
            Console.ReadLine();
        }
        catch
        {
            // Best-effort only (e.g. no console attached).
        }
    }
}

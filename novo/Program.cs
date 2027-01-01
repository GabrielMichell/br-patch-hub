namespace BrPatchHub;

// BR Patch Hub novo, do zero: a tela é HTML/CSS (igual à prévia aprovada)
// dentro de um WebView2; por baixo, as mecânicas reaproveitadas do Hub
// (catálogo online, capa automática, instalar tradução/mod, backup,
// SHA-256, restaurar, desinstalar, configurações, ajuda).
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Atualização automática do próprio app (mesmo mecanismo do Hub):
        // o exe novo baixado troca o antigo e reabre.
        if (args.Length >= 5 && args[0] == "--apply-update" &&
            int.TryParse(args[3], out var processId))
        {
            ApplicationConfiguration.Initialize();
            return UpdateInstaller.ApplyAndRestart(args[1], args[2], processId, args[4]);
        }

        ApplicationConfiguration.Initialize();
        try
        {
            Application.Run(new MainWindow());
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                var logPath = Path.Combine(AppContext.BaseDirectory, "BR-Patch-Hub-erro.txt");
                File.WriteAllText(logPath,
                    $"BR Patch Hub — erro ao abrir ({DateTime.Now:dd/MM/yyyy HH:mm:ss}){Environment.NewLine}{Environment.NewLine}{ex}");
            }
            catch { }
            MessageBox.Show(
                "O BR Patch Hub não conseguiu abrir." + Environment.NewLine + Environment.NewLine +
                ex.Message + Environment.NewLine + Environment.NewLine +
                "Um arquivo BR-Patch-Hub-erro.txt foi criado ao lado do programa com os detalhes.",
                "BR Patch Hub", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

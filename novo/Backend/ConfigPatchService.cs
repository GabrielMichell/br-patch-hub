using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Text.Json;

namespace BrPatchHub;

// Patch de configuração do Metro: Last Light (Patch Anti-Travamento).
// Só liga o V-Sync no user.cfg de cada perfil do jogo, com backup.
// Não toca nos arquivos do jogo nem na tradução — instala junto com ela
// ou sozinho, e desinstalar volta só essa linha ao valor de antes.
public sealed class ConfigPatchService(Action<string> log)
{
    public const string ModId = "metro-last-light-patch-anti-travamento";
    public const string GameId = "metro-last-light-ptbr";
    private const string BackupSuffix = ".bak-before-anti-freeze-patch";

    public static bool IsConfigPatch(GameMod mod) =>
        mod.Kind.Equals("config-patch", StringComparison.OrdinalIgnoreCase) ||
        mod.Id.Equals(ModId, StringComparison.OrdinalIgnoreCase);

    public static GameMod CreateMod() => new()
    {
        Id = ModId,
        Name = "Patch Anti-Travamento",
        Version = "0.1.0",
        Kind = "config-patch",
        Description = "Corrige o congelamento na conversa dos refugiados no capítulo Bandits, que trava o jogo e quase trava o PC. Liga o V-Sync na configuração do jogo, com backup. Não mexe nos arquivos do jogo nem na tradução — instala junto com ela ou sozinho.",
        Changelog =
        [
            "Primeira versão: corrige o congelamento no capítulo Bandits ligando o V-Sync",
            "Backup automático da configuração antes de aplicar",
            "Desinstalar volta o V-Sync para como estava, sem mexer na tradução",
        ],
    };

    // Garante o cartão do mod no jogo do Metro. Sem download válido no
    // catálogo online ele aparece como indisponível — o Hub não aplica
    // nada por conta própria sem o pacote publicado no GitHub.
    public static void EnsureMetroMod(Catalog catalog)
    {
        var metro = catalog.Translations.FirstOrDefault(t =>
            t.Id.Equals(GameId, StringComparison.OrdinalIgnoreCase));
        if (metro is null) return;
        if (!metro.Mods.Any(m => m.Id.Equals(ModId, StringComparison.OrdinalIgnoreCase)))
            metro.Mods.Add(CreateMod());
    }

    public static List<string> FindUserCfgs(string? baseDir = null)
    {
        baseDir ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "4A Games", "Metro LL");
        var found = new List<string>();
        if (!Directory.Exists(baseDir)) return found;
        var direct = Path.Combine(baseDir, "user.cfg");
        if (File.Exists(direct)) found.Add(direct);
        foreach (var dir in Directory.GetDirectories(baseDir).OrderBy(d => d))
        {
            var cfg = Path.Combine(dir, "user.cfg");
            if (File.Exists(cfg)) found.Add(cfg);
        }
        return found;
    }

    public static string? ReadVsync(string cfgPath)
    {
        var m = Regex.Match(ReadText(cfgPath), @"(?m)^r_vsync[ \t]+(\S+)");
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    public static bool IsApplied(List<string> cfgs) =>
        cfgs.Count > 0 && cfgs.All(c => ReadVsync(c) == "on");

    // "current" = aplicado em todos os perfis; senão "none".
    public string GetStatus() => IsApplied(FindUserCfgs()) ? "current" : "none";

    // Backup criado ao aplicar: sinal de que o patch passou pelo Hub.
    public bool HasBackup() => FindUserCfgs().Any(c => File.Exists(c + BackupSuffix));

    public string VerifyLine()
    {
        var cfgs = FindUserCfgs();
        if (cfgs.Count == 0)
            return "Patch Anti-Travamento: configuração do jogo (user.cfg) ainda não encontrada — abra o jogo uma vez pela Steam.";
        return IsApplied(cfgs)
            ? $"Patch Anti-Travamento: aplicado (V-Sync ligado em {cfgs.Count} perfil(is))."
            : "Patch Anti-Travamento: não aplicado (V-Sync desligado).";
    }

    private static void EnsureGameClosed()
    {
        if (Process.GetProcessesByName("MetroLL").Length > 0)
            throw new InvalidOperationException(
                "Feche o Metro: Last Light antes de aplicar ou remover o Patch Anti-Travamento.");
    }

    // Pacote obrigatório do GitHub: baixa, confere SHA-256 e valida o
    // patch.json de dentro do zip antes de aplicar qualquer coisa.
    public async Task VerifyPackageAsync(GameMod mod, CancellationToken cancellationToken)
    {
        if (!mod.IsAvailable)
            throw new InvalidDataException(
                $"{mod.Name} ainda está indisponível no Hub: o pacote dele ainda não foi publicado no GitHub. " +
                "Quando sair no catálogo, ele aparece aqui sozinho.");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"BR-Patch-Hub/{AppConstants.AppVersion}");
        var bytes = await http.GetByteArrayAsync(mod.DownloadUrl, cancellationToken);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!hash.Equals(mod.PackageSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Pacote do {mod.Name} falhou na conferência SHA-256.");
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("patch.json", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Pacote do {mod.Name} sem patch.json.");
        using var reader = new StreamReader(entry.Open());
        using var doc = JsonDocument.Parse(await reader.ReadToEndAsync(cancellationToken));
        string Field(string name) => doc.RootElement.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
        if (!Field("id").Equals(mod.Id, StringComparison.OrdinalIgnoreCase) ||
            !Field("kind").Equals("config-patch", StringComparison.OrdinalIgnoreCase) ||
            !Field("version").Equals(mod.Version, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"patch.json do {mod.Name} não bate com o catálogo (id/kind/version).");
        log($"{mod.Name}: pacote baixado do GitHub e conferido (SHA-256 + patch.json).");
    }

    // Liga o V-Sync em todos os perfis. Devolve quantos arquivos mudaram.
    public int Apply()
    {
        EnsureGameClosed();
        var cfgs = FindUserCfgs();
        if (cfgs.Count == 0)
            throw new InvalidOperationException(
                "Não achei a configuração do jogo (user.cfg). Abra o Metro: Last Light uma vez pela Steam, feche e tente de novo.");
        var changed = 0;
        foreach (var cfg in cfgs)
        {
            if (ReadVsync(cfg) == "on") continue;
            var backup = cfg + BackupSuffix;
            if (!File.Exists(backup)) File.Copy(cfg, backup);
            SetVsync(cfg, "on");
            if (ReadVsync(cfg) != "on")
                throw new InvalidOperationException("Não consegui confirmar o V-Sync ligado em " + cfg);
            changed++;
            log($"Patch Anti-Travamento: V-Sync ligado em {cfg} (backup: {backup}).");
        }
        if (changed == 0) log("Patch Anti-Travamento: já estava aplicado em todos os perfis.");
        return changed;
    }

    // Volta o V-Sync ao valor de antes do patch (lido do backup).
    // Sem backup, volta para desligado. Só mexe nessa linha.
    public int Restore()
    {
        EnsureGameClosed();
        var changed = 0;
        foreach (var cfg in FindUserCfgs())
        {
            var backup = cfg + BackupSuffix;
            var target = File.Exists(backup) ? ReadVsync(backup) ?? "off" : "off";
            if (ReadVsync(cfg) == target) continue;
            SetVsync(cfg, target);
            if (ReadVsync(cfg) != target)
                throw new InvalidOperationException("Não consegui confirmar a restauração em " + cfg);
            changed++;
            log($"Patch Anti-Travamento removido: V-Sync voltou para '{target}' em {cfg}.");
        }
        return changed;
    }

    private static void SetVsync(string cfgPath, string value)
    {
        var text = ReadText(cfgPath);
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var updated = Regex.IsMatch(text, @"(?m)^r_vsync[ \t]+\S+")
            ? Regex.Replace(text, @"(?m)^r_vsync[ \t]+\S+", "r_vsync " + value)
            : text.TrimEnd('\r', '\n') + newline + "r_vsync " + value + newline;
        var tmp = cfgPath + ".tmp-anti-freeze";
        File.WriteAllText(tmp, updated, Encoding.Latin1);
        var attrs = File.GetAttributes(cfgPath);
        if ((attrs & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(cfgPath, attrs & ~FileAttributes.ReadOnly);
        File.Move(tmp, cfgPath, overwrite: true);
    }

    private static string ReadText(string path) =>
        Encoding.Latin1.GetString(File.ReadAllBytes(path));
}

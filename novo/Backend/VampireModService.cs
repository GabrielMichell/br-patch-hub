using System.IO.Compression;
using System.Security.Cryptography;
using System.Net.Http;

namespace BrPatchHub;

// Mods reais do Vampire Survivors instalando pelo Hub, separados (Ideia A).
// NENHUM mod vai embutido no programa: DLL e base BepInEx são baixadas do
// GitHub pelo catálogo e conferidas por SHA-256 antes de instalar. Sem
// entrada online válida no catálogo, o mod fica indisponível na tela.
// Regras iguais às dos
// instaladores originais dos mods: backup antes de sobrescrever, ajustes do
// BepInEx.cfg, aviso do MelonLoader (version.dll) e remoção que só tira o
// que o Hub colocou, sem quebrar os outros mods.
public sealed class VampireModService
{
    public const string GameId = "vampire-survivors";
    public const string SteamAppId = "1794680";
    public const string GameExecutable = "VampireSurvivors.exe";

    // Dependência declarada no catálogo: assets[] com role "bepinex".
    public const string BepInExAssetRole = "bepinex";

    private readonly Storage _storage;
    private readonly Action<string> _log;

    public VampireModService(Storage storage, Action<string> log)
    {
        _storage = storage;
        _log = log;
    }

    public static bool IsVampire(Translation item) =>
        item.Id.Equals(GameId, StringComparison.OrdinalIgnoreCase);

    // Entrada do jogo injetada em memória (não entra no catalog.json oficial).
    public static Translation CreateGameEntry() => new()
    {
        Id = GameId,
        Game = "Vampire Survivors",
        Language = "pt-BR",
        Version = "",
        Description = "Mods do Gabriel Michel para o Vampire Survivors, instaláveis separados ou juntos pelo Hub. Este jogo não tem tradução no Hub — só mods.",
        ReleaseUrl = AppConstants.AuthorGitHubUrl,
        SteamAppId = SteamAppId,
        FolderHints = ["Vampire Survivors"],
        ExecutableHints = [GameExecutable],
        HasTranslation = false,
        Mods =
        [
            new GameMod
            {
                Id = "vampire-conforto",
                Name = "Vampire Conforto",
                Version = "1.0.0",
                Description = "Menu de conforto no F1 dentro da partida, já com o Sem Limite incluso: telas que pulam sozinhas, canto limpo com 20 armas e 20 passivas, XP/ouro ajustáveis e automático nas teclas. O controle é só o F1. Atenção: na primeira vez, o jogo pode demorar para abrir. O mod ainda está em desenvolvimento e pode ter bugs e queda de desempenho.",
                Changelog =
                [
                    "Menu completo no F1, sem câmera longe — já inclui o Sem Limite",
                    "Telas da partida pulam sozinhas com o automático ligado",
                    "Backup automático antes de instalar ou atualizar",
                    "Na primeira vez, o jogo pode demorar para abrir",
                    "Mod em desenvolvimento: pode ter bugs e queda de desempenho",
                ],
                DllFileName = "VampireConforto.dll",
            },
            new GameMod
            {
                Id = "vampire-liberar-tudo",
                Name = "Vampire Liberar Tudo",
                Version = "0.1.18",
                Description = "Libera personagens, armas e conquistas do jogo: entre na tela de Segredos e aperte F11. O Hub faz backup do save antes de instalar.",
                Changelog =
                [
                    "F11 na tela de Segredos libera tudo de uma vez",
                    "Backup do save antes de instalar",
                    "Desinstalar pelo Hub volta o jogo ao normal",
                ],
                DllFileName = "VampireLiberarTudo.dll",
            },
        ],
    };

    // Catálogo online manda em tudo (versão/URL/SHA). A entrada local só
    // garante o jogo na biblioteca; sem download válido no catálogo, os
    // mods aparecem como indisponíveis — nada é inventado nem embutido.
    public static void MergeCatalogEntry(Translation catalogEntry)
    {
        catalogEntry.HasTranslation = false;
        var known = CreateGameEntry().Mods;
        foreach (var mod in catalogEntry.Mods)
        {
            var local = known.FirstOrDefault(m => m.Id.Equals(mod.Id, StringComparison.OrdinalIgnoreCase));
            if (local is not null && string.IsNullOrWhiteSpace(mod.DllFileName))
                mod.DllFileName = local.DllFileName;
            // Aviso do Conforto sempre na tela, mesmo com catálogo antigo em cache.
            if (mod.Id.Equals("vampire-conforto", StringComparison.OrdinalIgnoreCase))
            {
                const string warning = "Atenção: na primeira vez, o jogo pode demorar para abrir. " +
                    "O mod ainda está em desenvolvimento e pode ter bugs e queda de desempenho.";
                if (!mod.Description.Contains("primeira vez", StringComparison.OrdinalIgnoreCase))
                    mod.Description = (mod.Description.TrimEnd() + " " + warning).Trim();
                foreach (var line in new[]
                {
                    "Na primeira vez, o jogo pode demorar para abrir",
                    "Mod em desenvolvimento: pode ter bugs e queda de desempenho",
                })
                    if (!mod.Changelog.Contains(line)) mod.Changelog.Add(line);
            }
        }
    }

    public enum ModStatus { NotInstalled, Current, DifferentVersion }

    private static string DllPath(string gamePath, GameMod mod) =>
        Path.Combine(gamePath, "BepInEx", "plugins", mod.DllFileName);

    public static bool BasePresent(string gamePath) =>
        Directory.Exists(Path.Combine(gamePath, "BepInEx", "core"));

    public static bool MelonLoaderPresent(string gamePath) =>
        File.Exists(Path.Combine(gamePath, "version.dll"));

    // Status lido do disco (vale também para instalação manual anterior):
    // hash igual ao do pacote = atualizado; DLL presente com outro hash =
    // versão diferente/atualizável; sem DLL = não instalado.
    public ModStatus GetStatus(string? gamePath, GameMod mod)
    {
        if (string.IsNullOrWhiteSpace(gamePath)) return ModStatus.NotInstalled;
        var dll = DllPath(gamePath, mod);
        if (!File.Exists(dll)) return ModStatus.NotInstalled;
        try
        {
            var hash = Sha256File(dll);
            return hash.Equals(mod.ExpectedSha256.Length > 0 ? mod.ExpectedSha256 : mod.DllSha256, StringComparison.OrdinalIgnoreCase)
                ? ModStatus.Current
                : ModStatus.DifferentVersion;
        }
        catch { return ModStatus.DifferentVersion; }
    }

    public bool AnyInstalled(string? gamePath, Translation item) =>
        item.EffectiveMods.Any(m => GetStatus(gamePath, m) != ModStatus.NotInstalled);

    public async Task InstallAsync(Translation item, GameMod mod, string gamePath,
        bool renameMelonLoader, IProgress<ProgressInfo>? progress, CancellationToken cancellationToken)
    {
        if (!File.Exists(Path.Combine(gamePath, GameExecutable)))
            throw new InvalidDataException($"Não achei o {GameExecutable} na pasta indicada:\r\n{gamePath}");

        progress?.Report(new ProgressInfo($"Conferindo pacote do {mod.Name}...", 5));
        var dllBytes = await GetDllBytesAsync(mod, progress, cancellationToken);
        VerifyHash(dllBytes, mod.DllSha256, mod.DllFileName);
        // Base só baixa se o jogo ainda não tem; sem dependência válida no
        // catálogo, para aqui — antes de mexer em qualquer arquivo.
        byte[]? bepinexBytes = null;
        if (!BasePresent(gamePath))
        {
            progress?.Report(new ProgressInfo("Baixando a base compartilhada dos mods (BepInEx) do GitHub...", 10));
            bepinexBytes = await GetBepInExBytesAsync(mod, cancellationToken);
        }

        var key = Storage.ModKey(item.Id, mod.Id);
        var previous = _storage.FindModRecord(item.Id, mod.Id);
        var backupRoot = Path.Combine(_storage.BackupRoot, "mods", item.Id, mod.Id,
            DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backupRoot);

        progress?.Report(new ProgressInfo("Fazendo backup do save...", 12));
        BackupSave(backupRoot);

        var record = new InstalledModRecord
        {
            GameId = item.Id,
            ModId = mod.Id,
            Version = mod.Version,
            GamePath = gamePath,
            BackupRoot = backupRoot,
            DllRelativePath = $"BepInEx/plugins/{mod.DllFileName}",
            InstalledHash = mod.ExpectedSha256,
            InstalledAt = DateTimeOffset.Now,
            // Numa atualização/reparo, preserva o rastro original do que o
            // Hub colocou (senão o desinstalar perderia a base/backups).
            PreviousDllBackupPath = previous?.PreviousDllBackupPath ?? "",
            BepInExInstalledByHub = previous?.BepInExInstalledByHub ?? false,
            BepInExFiles = previous?.BepInExFiles ?? [],
            BepInExBackups = previous?.BepInExBackups ?? [],
            BepInExConfigCreatedByHub = previous?.BepInExConfigCreatedByHub ?? false,
            BepInExConfigBackupPath = previous?.BepInExConfigBackupPath ?? "",
            MelonLoaderRenamedByHub = previous?.MelonLoaderRenamedByHub ?? false,
        };

        // MelonLoader: só renomeia com confirmação de quem chamou.
        if (MelonLoaderPresent(gamePath) && renameMelonLoader)
        {
            var versionDll = Path.Combine(gamePath, "version.dll");
            var disabled = Path.Combine(gamePath, "version.dll.melon.off");
            if (File.Exists(disabled))
                BackupExistingFile(disabled, backupRoot, "version.dll.melon.off");
            ClearReadOnly(versionDll);
            File.Move(versionDll, disabled, true);
            record.MelonLoaderRenamedByHub = true;
            _log("MelonLoader desligado: version.dll renomeado para version.dll.melon.off (dá para desfazer desinstalando).");
        }

        // Base compartilhada: instala uma vez; se já existe, mantém a que
        // está lá para não quebrar outros mods.
        if (!BasePresent(gamePath))
        {
            progress?.Report(new ProgressInfo("Instalando a base compartilhada dos mods (BepInEx)...", 25));
            record.BepInExFiles = ExtractBepInEx(bepinexBytes!, gamePath, backupRoot, record.BepInExBackups, progress, cancellationToken);
            record.BepInExInstalledByHub = true;
            _log($"Base BepInEx instalada ({record.BepInExFiles.Count} arquivos).");
        }
        else
        {
            _log("Base BepInEx já estava instalada: mantive a que estava lá.");
        }

        progress?.Report(new ProgressInfo("Ajustando a configuração da base...", 70));
        AdjustBepInExConfig(gamePath, backupRoot, record);

        progress?.Report(new ProgressInfo($"Instalando {mod.Name} v{mod.Version}...", 85));
        var target = DllPath(gamePath, mod);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target) && string.IsNullOrWhiteSpace(record.PreviousDllBackupPath))
        {
            // Havia uma DLL antes (manual ou outra versão): guarda para
            // voltar ao desinstalar. Se já era a nossa, o backup original
            // continua valendo.
            var existingHash = Sha256File(target);
            if (!existingHash.Equals(mod.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                record.PreviousDllBackupPath = BackupExistingFile(target, backupRoot, mod.DllFileName);
        }
        await WriteFileWithRetryAsync(target, dllBytes, cancellationToken);
        var writtenHash = await FileTools.Sha256Async(target, cancellationToken);
        if (!writtenHash.Equals(mod.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"O arquivo {mod.DllFileName} não conferiu depois de gravar (SHA-256). Feche o jogo e tente de novo.");

        _storage.InstalledMods[key] = record;
        _storage.SaveInstalledMods();
        progress?.Report(new ProgressInfo($"{mod.Name} v{mod.Version} instalado.", 100));
        _log($"{mod.Name} v{mod.Version} instalado em {target}. Backup em {backupRoot}.");
    }

    // Desinstala só este mod: remove a DLL dele (restaurando a que havia
    // antes, se havia) e só remove a base se foi o Hub que colocou e
    // nenhum plugin restar. Devolve true se a base foi removida.
    public async Task<bool> UninstallAsync(Translation item, GameMod mod, string gamePath,
        IProgress<ProgressInfo>? progress, CancellationToken cancellationToken)
    {
        var key = Storage.ModKey(item.Id, mod.Id);
        var record = _storage.FindModRecord(item.Id, mod.Id);
        var backupRoot = record?.BackupRoot ?? Path.Combine(_storage.BackupRoot, "mods", item.Id, mod.Id,
            DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backupRoot);

        progress?.Report(new ProgressInfo($"Removendo {mod.Name}...", 30));
        var target = DllPath(gamePath, mod);
        if (File.Exists(target))
        {
            // Nunca apaga sem backup: a DLL atual vai para a pasta de backup.
            BackupExistingFile(target, backupRoot, $"removido-{mod.DllFileName}");
            ClearReadOnly(target);
            File.Delete(target);
            _log($"{mod.Name} removido: {target}.");
        }
        if (record is not null && !string.IsNullOrWhiteSpace(record.PreviousDllBackupPath)
            && File.Exists(record.PreviousDllBackupPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(record.PreviousDllBackupPath, target, true);
            _log($"DLL anterior de {mod.Name} restaurada do backup.");
        }

        var baseRemoved = false;
        if (record is not null)
        {
            _storage.InstalledMods.Remove(key);
            baseRemoved = TryRemoveBase(item, record, gamePath, backupRoot);
            // Se a base ficou porque outro mod do Hub continua, passa o
            // rastro dela para esse outro registro.
            if (!baseRemoved && record.BepInExInstalledByHub)
                TransferBaseOwnership(item, record);
            if (record.MelonLoaderRenamedByHub && !AnyHubModRemaining(item))
            {
                var disabled = Path.Combine(gamePath, "version.dll.melon.off");
                var versionDll = Path.Combine(gamePath, "version.dll");
                if (File.Exists(disabled) && !File.Exists(versionDll))
                {
                    File.Move(disabled, versionDll);
                    _log("MelonLoader devolvido ao nome original (version.dll).");
                }
            }
            _storage.SaveInstalledMods();
        }
        progress?.Report(new ProgressInfo($"{mod.Name} removido.", 100));
        await Task.CompletedTask;
        return baseRemoved;
    }

    private bool AnyHubModRemaining(Translation item) =>
        _storage.InstalledMods.Values.Any(r => r.GameId.Equals(item.Id, StringComparison.OrdinalIgnoreCase));

    private void TransferBaseOwnership(Translation item, InstalledModRecord from)
    {
        var next = _storage.InstalledMods.Values.FirstOrDefault(r =>
            r.GameId.Equals(item.Id, StringComparison.OrdinalIgnoreCase));
        if (next is null || next.BepInExInstalledByHub) return;
        next.BepInExInstalledByHub = true;
        next.BepInExFiles = from.BepInExFiles;
        next.BepInExBackups = from.BepInExBackups;
        next.BepInExConfigCreatedByHub = from.BepInExConfigCreatedByHub;
        next.BepInExConfigBackupPath = from.BepInExConfigBackupPath;
        next.MelonLoaderRenamedByHub = from.MelonLoaderRenamedByHub;
        _log("Base BepInEx mantida para os mods que continuam instalados.");
    }

    private bool TryRemoveBase(Translation item, InstalledModRecord record, string gamePath, string backupRoot)
    {
        if (!record.BepInExInstalledByHub || record.BepInExFiles.Count == 0)
        {
            _log("Base BepInEx mantida (não foi o Hub que colocou, ou sem registro dela).");
            return false;
        }
        var pluginsDir = Path.Combine(gamePath, "BepInEx", "plugins");
        var remaining = Directory.Exists(pluginsDir)
            ? Directory.EnumerateFiles(pluginsDir, "*.dll", SearchOption.AllDirectories).ToList()
            : [];
        if (remaining.Count > 0)
        {
            _log($"Base BepInEx mantida: ainda há {remaining.Count} plugin(s) em BepInEx/plugins.");
            return false;
        }
        var removed = 0;
        foreach (var relative in record.BepInExFiles)
        {
            string target;
            try { target = FileTools.ResolveInside(gamePath, relative); }
            catch { continue; }
            if (!File.Exists(target)) continue;
            BackupExistingFile(target, backupRoot, Path.Combine("base-removida", relative));
            ClearReadOnly(target);
            File.Delete(target);
            removed++;
        }
        // Arquivos que já existiam antes da base voltam do backup.
        foreach (var backup in record.BepInExBackups)
        {
            if (string.IsNullOrWhiteSpace(backup.BackupPath) || !File.Exists(backup.BackupPath)) continue;
            var target = FileTools.ResolveInside(gamePath, backup.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(backup.BackupPath, target, true);
        }
        if (record.BepInExConfigCreatedByHub)
        {
            var cfg = Path.Combine(gamePath, "BepInEx", "config", "BepInEx.cfg");
            if (File.Exists(cfg))
            {
                BackupExistingFile(cfg, backupRoot, "BepInEx.cfg.removido");
                File.Delete(cfg);
            }
        }
        else if (!string.IsNullOrWhiteSpace(record.BepInExConfigBackupPath)
                 && File.Exists(record.BepInExConfigBackupPath))
        {
            var cfg = Path.Combine(gamePath, "BepInEx", "config", "BepInEx.cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
            File.Copy(record.BepInExConfigBackupPath, cfg, true);
        }
        // Limpa pastas vazias da base, sem apagar o que tiver algo dentro.
        foreach (var folder in new[] { "BepInEx", "dotnet" })
        {
            var root = Path.Combine(gamePath, folder);
            if (!Directory.Exists(root)) continue;
            foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                         .OrderByDescending(d => d.Length))
            {
                try { Directory.Delete(dir, false); } catch { /* com conteúdo: fica */ }
            }
            try { Directory.Delete(root, false); } catch { /* idem */ }
        }
        _log($"Base BepInEx removida ({removed} arquivos; cópia guardada no backup).");
        return true;
    }

    // Verificação por mod: hash da DLL + base presente.
    public List<string> Verify(Translation item, string gamePath)
    {
        var lines = new List<string>();
        lines.Add(BasePresent(gamePath)
            ? "Base compartilhada (BepInEx): presente."
            : "Base compartilhada (BepInEx): NÃO encontrada — os mods não carregam sem ela.");
        foreach (var mod in item.EffectiveMods)
        {
            var status = GetStatus(gamePath, mod);
            lines.Add(status switch
            {
                ModStatus.Current => $"{mod.Name} v{mod.Version}: instalado e conferido (SHA-256 OK).",
                ModStatus.DifferentVersion => $"{mod.Name}: DLL presente, mas de versão diferente da v{mod.Version} do Hub.",
                _ => $"{mod.Name} v{mod.Version}: não instalado.",
            });
        }
        return lines;
    }

    // ---------- peças internas ----------

    // Download obrigatório do GitHub, com SHA-256 do pacote e da DLL.
    // Sem catálogo online válido não há instalação — sem cópia embutida.
    private async Task<byte[]> GetDllBytesAsync(GameMod mod, IProgress<ProgressInfo>? progress, CancellationToken cancellationToken)
    {
        if (!mod.IsAvailable)
            throw new InvalidDataException(
                $"{mod.Name} ainda está indisponível no Hub: o pacote dele ainda não foi publicado no GitHub. " +
                "Quando sair no catálogo, ele aparece aqui sozinho.");
        progress?.Report(new ProgressInfo($"Baixando {mod.Name} do GitHub...", 8));
        var package = await DownloadGitHubAsync(mod.DownloadUrl, cancellationToken);
        VerifyHash(package, mod.PackageSha256, mod.PackageFileName.Length > 0 ? mod.PackageFileName : mod.Name);
        if (!mod.DownloadUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return package;
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(mod.DllFileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Pacote do {mod.Name} sem {mod.DllFileName}.");
        using var stream = entry.Open();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, cancellationToken);
        return ms.ToArray();
    }

    private async Task<byte[]> GetBepInExBytesAsync(GameMod mod, CancellationToken cancellationToken)
    {
        var asset = mod.Assets.FirstOrDefault(a =>
            a.Role.Equals(BepInExAssetRole, StringComparison.OrdinalIgnoreCase));
        if (asset is null || !GameMod.IsGitHubHttps(asset.DownloadUrl) || !GameMod.IsSha256(asset.Sha256))
            throw new InvalidDataException(
                $"{mod.Name} ainda está indisponível no Hub: a base compartilhada (BepInEx) " +
                "ainda não foi publicada no GitHub para este mod.");
        var bytes = await DownloadGitHubAsync(asset.DownloadUrl, cancellationToken);
        VerifyHash(bytes, asset.Sha256, asset.FileName.Length > 0 ? asset.FileName : "base BepInEx");
        return bytes;
    }

    private static async Task<byte[]> DownloadGitHubAsync(string url, CancellationToken cancellationToken)
    {
        if (!GameMod.IsGitHubHttps(url))
            throw new InvalidDataException("O pacote do mod deve usar uma URL HTTPS do GitHub.");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"BR-Patch-Hub/{AppConstants.AppVersion}");
        return await http.GetByteArrayAsync(url, cancellationToken);
    }

    private static void VerifyHash(byte[] bytes, string expected, string name)
    {
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!hash.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"O pacote {name} baixado do GitHub não conferiu (SHA-256). Tente de novo; se continuar, avise o Gabriel.");
    }

    internal static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private List<string> ExtractBepInEx(byte[] zipBytes, string gamePath, string backupRoot,
        List<InstalledFile> backups, IProgress<ProgressInfo>? progress, CancellationToken cancellationToken)
    {
        var extracted = new List<string>();
        using var archive = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read);
        var files = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
        for (var i = 0; i < files.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = files[i];
            var relative = entry.FullName.Replace('\\', '/');
            var target = FileTools.ResolveInside(gamePath, relative);
            if (File.Exists(target) && backups.All(b => !b.RelativePath.Equals(relative, StringComparison.OrdinalIgnoreCase)))
            {
                var backupPath = BackupExistingFile(target, backupRoot, Path.Combine("base-anterior", relative));
                backups.Add(new InstalledFile { RelativePath = relative, BackupPath = backupPath });
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            ClearReadOnly(target);
            using var input = entry.Open();
            using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
            extracted.Add(relative);
            if (i % 25 == 0)
                progress?.Report(new ProgressInfo("Instalando a base compartilhada dos mods (BepInEx)...",
                    25 + (int)(40.0 * i / Math.Max(1, files.Count))));
        }
        return extracted;
    }

    // Ajustes obrigatórios do BepInEx.cfg, preservando o resto do arquivo:
    // UnityLogListening=false (sem isto o jogo pode fechar sozinho),
    // console desligado (sem janelinha preta) e log em disco ligado.
    private void AdjustBepInExConfig(string gamePath, string backupRoot, InstalledModRecord record)
    {
        var cfg = Path.Combine(gamePath, "BepInEx", "config", "BepInEx.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
        if (!File.Exists(cfg))
        {
            File.WriteAllText(cfg,
                "## Arquivo de configuracao do BepInEx (criado pelo BR Patch Hub).\n" +
                "## O BepInEx completa o resto na primeira abertura.\n\n" +
                "[Logging]\n\n## Sem isto o jogo pode fechar sozinho ao abrir.\nUnityLogListening = false\n\n" +
                "[Logging.Console]\n\n## Janelinha preta de registro desligada.\nEnabled = false\n\n" +
                "[Logging.Disk]\n\n## O arquivo LogOutput.log continua sendo gerado.\nEnabled = true\n");
            record.BepInExConfigCreatedByHub = true;
            _log("Configuração da base criada com os ajustes dos mods.");
            return;
        }
        if (string.IsNullOrWhiteSpace(record.BepInExConfigBackupPath))
            record.BepInExConfigBackupPath = BackupExistingFile(cfg, backupRoot, "BepInEx.cfg.anterior");
        var lines = File.ReadAllLines(cfg).ToList();
        EnsureKey(lines, "Logging", "UnityLogListening", "false");
        EnsureKey(lines, "Logging.Console", "Enabled", "false");
        EnsureKey(lines, "Logging.Disk", "Enabled", "true");
        File.WriteAllLines(cfg, lines);
        _log("Configuração da base conferida (abertura, janelinha desligada e log em disco).");
    }

    internal static void EnsureKey(List<string> lines, string section, string key, string value)
    {
        string? current = null;
        var sectionIndex = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var text = lines[i].Trim();
            if (text.StartsWith('[') && text.EndsWith(']'))
            {
                current = text[1..^1].Trim();
                if (current.Equals(section, StringComparison.OrdinalIgnoreCase)) sectionIndex = i;
                continue;
            }
            if (current is not null && current.Equals(section, StringComparison.OrdinalIgnoreCase)
                && text.Contains('=') && text.Split('=', 2)[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"{key} = {value}";
                return;
            }
        }
        if (sectionIndex < 0)
        {
            lines.Add("");
            lines.Add($"[{section}]");
            lines.Add("");
            lines.Add($"{key} = {value}");
        }
        else lines.Insert(sectionIndex + 1, $"{key} = {value}");
    }

    private void BackupSave(string backupRoot)
    {
        try
        {
            var saves = FindSaveFiles();
            if (saves.Count == 0)
            {
                _log("Aviso: não achei o arquivo de save para backup. O mod não mexe no save; confira se o jogo já foi aberto uma vez.");
                return;
            }
            var folder = Path.Combine(backupRoot, "save");
            Directory.CreateDirectory(folder);
            var origins = new List<string>();
            for (var i = 0; i < saves.Count; i++)
            {
                var destination = Path.Combine(folder, $"{i + 1:00}-{Path.GetFileName(saves[i])}");
                File.Copy(saves[i], destination, true);
                origins.Add($"{saves[i]}  ->  {destination}");
            }
            File.WriteAllLines(Path.Combine(folder, "origens.txt"), origins);
            _log($"Backup do save feito ({saves.Count} arquivo(s)) em {folder}.");
        }
        catch (Exception ex)
        {
            _log($"Aviso: não consegui fazer backup do save ({ex.Message}). A instalação continua.");
        }
    }

    private static List<string> FindSaveFiles()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddGlob(string pattern)
        {
            try
            {
                var directory = Path.GetDirectoryName(pattern);
                var search = Path.GetFileName(pattern);
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
                foreach (var file in Directory.EnumerateFiles(directory, search))
                    if (!Path.GetFileName(file).Contains("backup", StringComparison.OrdinalIgnoreCase))
                        found.Add(file);
            }
            catch { /* pasta inacessível: segue */ }
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(profile))
            AddGlob(Path.Combine(profile, "AppData", "LocalLow", "poncle", "Vampire Survivors", "SaveData*"));
        if (!string.IsNullOrWhiteSpace(appData))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(appData, "Vampire_Survivors*"))
                    foreach (var file in Directory.EnumerateFiles(dir, "SaveData*", SearchOption.AllDirectories))
                        if (!Path.GetFileName(file).Contains("backup", StringComparison.OrdinalIgnoreCase))
                            found.Add(file);
            }
            catch { }
        }
        if (!string.IsNullOrWhiteSpace(local))
        {
            try
            {
                var packages = Path.Combine(local, "Packages");
                if (Directory.Exists(packages))
                    foreach (var dir in Directory.EnumerateDirectories(packages, "poncle.VampireSurvivors*"))
                        foreach (var file in Directory.EnumerateFiles(dir, "SaveData*", SearchOption.AllDirectories))
                            if (!Path.GetFileName(file).Contains("backup", StringComparison.OrdinalIgnoreCase))
                                found.Add(file);
            }
            catch { }
        }
        return found.OrderByDescending(f => File.GetLastWriteTimeUtc(f)).ToList();
    }

    private static string BackupExistingFile(string source, string backupRoot, string relative)
    {
        var destination = Path.Combine(backupRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (File.Exists(destination))
        {
            var stamp = DateTime.Now.ToString("HHmmss");
            destination = Path.Combine(Path.GetDirectoryName(destination)!,
                $"{Path.GetFileNameWithoutExtension(destination)}-{stamp}{Path.GetExtension(destination)}");
        }
        File.Copy(source, destination, false);
        return destination;
    }

    private static void ClearReadOnly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
        }
        catch { }
    }

    private static async Task WriteFileWithRetryAsync(string target, byte[] bytes, CancellationToken cancellationToken)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                ClearReadOnly(target);
                await File.WriteAllBytesAsync(target, bytes, cancellationToken);
                return;
            }
            catch (IOException ex) { last = ex; }
            catch (UnauthorizedAccessException ex) { last = ex; }
            await Task.Delay(1000, cancellationToken);
        }
        throw new IOException(
            $"Não consegui gravar {Path.GetFileName(target)}: o Windows segurou o arquivo.\r\n\r\n" +
            "Feche o Vampire Survivors de vez e tente de novo. Se continuar, pause o antivírus por uns minutos.",
            last);
    }
}

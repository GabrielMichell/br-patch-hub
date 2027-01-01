using System.Text.Json.Serialization;

namespace BrPatchHub;

public sealed class Catalog
{
    public int SchemaVersion { get; set; }
    public string CatalogName { get; set; } = "";
    public DateTimeOffset? UpdatedAt { get; set; }
    public List<Translation> Translations { get; set; } = [];
}

public sealed class Translation
{
    public string Id { get; set; } = "";
    public string Game { get; set; } = "";
    public string Language { get; set; } = "pt-BR";
    public string Version { get; set; } = "";
    public List<string> Changelog { get; set; } = [];
    public string PackageType { get; set; } = "zip";
    public string Description { get; set; } = "";
    public string ReleaseUrl { get; set; } = "";
    public string SteamAppId { get; set; } = "";
    public List<string> FolderHints { get; set; } = [];
    public List<string> ExecutableHints { get; set; } = [];
    public List<InstallRule> Install { get; set; } = [];
    public List<InstallOperation> Operations { get; set; } = [];
    public List<PackageAsset> Assets { get; set; } = [];
    public List<CleanupFile> SteamCleanup { get; set; } = [];
    public LanguagePreferenceRepair? LanguagePreferenceRepair { get; set; }
    // Componente mod opcional do mesmo jogo (retrocompatível: catálogos
    // antigos sem "mod" continuam válidos). Tradução e mod têm versão,
    // download, SHA-256, changelog e backup próprios, para instalar só um,
    // só o outro ou os dois sem um apagar o outro.
    public GameMod? Mod { get; set; }
    // Lista de mods do jogo (Ideia A): um jogo pode ter vários mods, cada
    // um marcável separadamente. Catálogos com só "mod" (único) e catálogos
    // sem nenhum dos dois continuam válidos — ver EffectiveMods().
    public List<GameMod> Mods { get; set; } = [];

    // Jogo só de mods (ex.: Vampire Survivors): sem cartão de tradução.
    [JsonIgnore] public bool HasTranslation { get; set; } = true;

    [JsonIgnore]
    public IReadOnlyList<GameMod> EffectiveMods =>
        Mods.Count > 0 ? Mods : Mod is not null ? [Mod] : [];

    [JsonIgnore] public string DisplayName => $"{Game} | {Language} | v{Version}";
    public override string ToString() => DisplayName;
}

public sealed class GameMod
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "Mod";
    public string Version { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> Changelog { get; set; } = [];
    public string ReleaseUrl { get; set; } = "";
    // Pacote online do mod (igual tradução): o Hub baixa SÓ do GitHub pelo
    // catálogo e confere SHA-256 do pacote e da DLL. Mod nenhum vai
    // embutido no programa; sem entrada online válida, fica indisponível.
    public string DownloadUrl { get; set; } = "";
    public string PackageFileName { get; set; } = "";
    public string PackageSha256 { get; set; } = "";
    public long PackageSizeBytes { get; set; }
    public string DllSha256 { get; set; } = "";
    // Tipo do mod: "" = arquivos/DLL; "config-patch" = só mexe numa
    // configuração do jogo (ex.: Patch Anti-Travamento do Metro).
    public string Kind { get; set; } = "";
    public List<InstallRule> Install { get; set; } = [];
    public List<InstallOperation> Operations { get; set; } = [];
    public List<PackageAsset> Assets { get; set; } = [];
    // Cartão de exemplo que não baixa nem instala nada (marcado na tela).
    [JsonIgnore] public bool IsExample { get; set; }
    public string DllFileName { get; set; } = "";
    [JsonIgnore] public string ExpectedSha256 => DllSha256;
    [JsonIgnore] public long SizeBytes => PackageSizeBytes;
    // Disponível de verdade só com download HTTPS do GitHub + SHA-256
    // válidos no catálogo (e DLL identificada, salvo config-patch).
    [JsonIgnore] public bool IsAvailable =>
        IsGitHubHttps(DownloadUrl) && IsSha256(PackageSha256) &&
        (Kind.Equals("config-patch", StringComparison.OrdinalIgnoreCase) ||
         (!string.IsNullOrWhiteSpace(DllFileName) && IsSha256(DllSha256)));
    public static bool IsSha256(string? v) => v is { Length: 64 } && v.All(Uri.IsHexDigit);
    public static bool IsGitHubHttps(string? v) =>
        Uri.TryCreate(v, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        (u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
         u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
}

public sealed class InstallRule { public string From { get; set; } = "."; public string To { get; set; } = "game"; }
public sealed class InstallOperation
{
    public string Type { get; set; } = "copy";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public int Alignment { get; set; } = 1;
    public long ExpectedSize { get; set; }
}
public sealed class PackageAsset { public string Role { get; set; } = "package"; public string FileName { get; set; } = ""; public string DownloadUrl { get; set; } = ""; public string Sha256 { get; set; } = ""; }
public sealed class CleanupFile { public string Path { get; set; } = ""; public string Sha256 { get; set; } = ""; }
public sealed class LanguagePreferenceRepair { public string Path { get; set; } = ""; public string From { get; set; } = ""; public string To { get; set; } = ""; }

public sealed class AppConfig
{
    public string CatalogUrl { get; set; } = AppConstants.CatalogUrl;
    public Dictionary<string, string> GamePaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset? LastCatalogCheck { get; set; }
    // Configurações do usuário (tela Configurações). Todas têm efeito real
    // ligado às mecânicas do app; padrões iguais ao comportamento de antes.
    public bool ScanSteamOnStartup { get; set; } = true;
    public bool CheckCatalogOnStartup { get; set; } = true;
    public bool ConfirmBeforeInstallOrRemove { get; set; } = true;
    public bool ShowTechnicalLogOnError { get; set; } = true;
    public bool CheckAppUpdateOnStartup { get; set; } = true;
    public bool NotifyTranslationUpdates { get; set; } = true;
    public bool AutomaticBackup { get; set; } = true;
}

public sealed class InstalledTranslation
{
    public string Id { get; set; } = "";
    public string Game { get; set; } = "";
    public string Version { get; set; } = "";
    public string GamePath { get; set; } = "";
    public string BackupRoot { get; set; } = "";
    public string PackageType { get; set; } = "zip";
    public string SteamAppId { get; set; } = "";
    public DateTimeOffset InstalledAt { get; set; }
    public List<InstalledFile> Files { get; set; } = [];
    public NotebookMigrationRecord? NotebookMigration { get; set; }
}

public sealed class NotebookMigrationRecord
{
    public string PersistentRoot { get; set; } = "";
    public string BackupRoot { get; set; } = "";
    public string ModelRelativePath { get; set; } = "Lucius3_Data/StreamingAssets/Notebook.xml";
    public List<NotebookMigrationFile> Files { get; set; } = [];
}

public sealed class NotebookMigrationFile
{
    public string RelativePath { get; set; } = "";
    public string BackupPath { get; set; } = "";
    public int TextCount { get; set; }
}

public sealed class InstalledFile
{
    public string RelativePath { get; set; } = "";
    public string InstalledHash { get; set; } = "";
    public long InstalledSize { get; set; }
    public DateTime? VerifiedWriteTimeUtc { get; set; }
    public string? BackupPath { get; set; }
    public string RestoreMethod { get; set; } = "";
}

// Registro persistente de um mod instalado pelo Hub (backup, restauração
// e desinstalação por mod). O status na tela também lê o disco, então mod
// instalado manualmente antes aparece como instalado mesmo sem registro.
public sealed class InstalledModRecord
{
    public string GameId { get; set; } = "";
    public string ModId { get; set; } = "";
    public string Version { get; set; } = "";
    public string GamePath { get; set; } = "";
    public string BackupRoot { get; set; } = "";
    public string DllRelativePath { get; set; } = "";
    public string InstalledHash { get; set; } = "";
    // DLL que já existia antes (instalação manual/outra versão), guardada
    // no backup para voltar ao desinstalar. Vazio = não havia DLL antes.
    public string PreviousDllBackupPath { get; set; } = "";
    // Base compartilhada (BepInEx): só é removida se foi o Hub que colocou
    // e nenhum plugin restar na pasta.
    public bool BepInExInstalledByHub { get; set; }
    public List<string> BepInExFiles { get; set; } = [];
    public List<InstalledFile> BepInExBackups { get; set; } = [];
    public bool BepInExConfigCreatedByHub { get; set; }
    public string BepInExConfigBackupPath { get; set; } = "";
    public bool MelonLoaderRenamedByHub { get; set; }
    public DateTimeOffset InstalledAt { get; set; }
}

public sealed class AppVersionManifest { public string Version { get; set; } = ""; public string ReleaseUrl { get; set; } = ""; public string DownloadUrl { get; set; } = ""; public string Sha256 { get; set; } = ""; public string Notes { get; set; } = ""; }
public sealed record ProgressInfo(string Message, int? Percent = null);
public sealed record RemovalResult(bool RequiresSteamRestore, int CleanedFiles, bool LanguageRepaired);
public enum InstallationHealth { Healthy, OriginalRestored, Modified }

public static class AppConstants
{
    public const string AppName = "BR Patch Hub";
    public const string AppVersion = "3.3.1";
    // Pacote de teste: não se troca sozinho pela versão oficial ao abrir
    // (só avisa no registro). Nada disso aparece na tela.
    public static readonly bool SuppressSelfUpdate = false;
    public const string AuthorGitHubUrl = "https://github.com/GabrielMichell";
    public const string OfficialRepositoryUrl = "https://github.com/GabrielMichell/br-patch-hub";
    public const string CatalogUrl = "https://raw.githubusercontent.com/GabrielMichell/br-patch-hub/main/catalog.json";
    public const string VersionUrl = "https://raw.githubusercontent.com/GabrielMichell/br-patch-hub/main/app-version.json";
}

using System.Diagnostics;
using System.Text.Json;

namespace BrPatchHub;

// Ponte entre a tela nova (HTML/CSS) e as mecânicas do Hub.
// A tela manda comandos em JSON; daqui voltam estado, progresso e avisos.
public sealed class HubBridge
{
    private readonly Storage _storage = new();
    private readonly OnlineServices _online;
    private readonly TranslationService _translations;
    private readonly VampireModService _vampireMods;
    private readonly ConfigPatchService _configPatch;
    private readonly List<string> _log = [];
    private readonly Dictionary<string, string> _foundPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _verificationRequired = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string? Portrait, string? Banner)> _art = new(StringComparer.OrdinalIgnoreCase);
    private Catalog _catalog = new();
    private bool _connected;
    private bool _busy;
    private string _generalStatus = "Tudo atualizado!";
    private string _lastCheck = "—";

    public Action<string>? SendToPage;
    public Func<string, string, bool>? ConfirmDialog;      // título, mensagem -> sim/não (janela nativa)
    public Func<string?>? PickFolder;                      // seletor de pasta nativo
    public Action<string, string>? ShowMessage;            // título, mensagem

    public HubBridge()
    {
        _online = new OnlineServices(_storage);
        _translations = new TranslationService(_storage, Log);
        _vampireMods = new VampireModService(_storage, Log);
        _configPatch = new ConfigPatchService(Log);
        _catalog = LoadLocalCatalog();
    }

    private void Log(string message)
    {
        lock (_log) _log.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
    }

    private Catalog LoadLocalCatalog()
    {
        var catalog = _storage.LoadCatalogCache();
        if (catalog is null)
        {
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "catalog.json");
                if (File.Exists(path))
                    catalog = JsonSerializer.Deserialize<Catalog>(File.ReadAllText(path),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (Exception ex) { Log($"Catálogo local ilegível: {ex.Message}"); }
        }
        catalog ??= new Catalog();
        EnsureVampire(catalog);
        ConfigPatchService.EnsureMetroMod(catalog);
        return catalog;
    }

    private static void EnsureVampire(Catalog catalog)
    {
        var vampire = catalog.Translations.FirstOrDefault(t => VampireModService.IsVampire(t));
        if (vampire is null) catalog.Translations.Add(VampireModService.CreateGameEntry());
        else VampireModService.MergeCatalogEntry(vampire);
        // Ordem da prévia aprovada: Alice primeiro, depois o resto como no catálogo.
        catalog.Translations = catalog.Translations
            .OrderByDescending(t => t.Id.Contains("alice", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    // ---------- estado para a tela ----------
    private string StateOf(Translation item)
    {
        if (VampireModService.IsVampire(item))
        {
            if (!_foundPaths.TryGetValue(item.Id, out var modPath)) return "notfound";
            var statuses = item.EffectiveMods.Select(m => _vampireMods.GetStatus(modPath, m)).ToList();
            return statuses.Any(s => s == VampireModService.ModStatus.DifferentVersion) ? "update"
                : statuses.Any(s => s == VampireModService.ModStatus.Current) ? "installed" : "available";
        }
        if (_storage.Installed.TryGetValue(item.Id, out var installed) &&
            _foundPaths.ContainsKey(item.Id) && Directory.Exists(installed.GamePath))
        {
            if (_verificationRequired.Contains(item.Id) ||
                !SemanticVersion.TryCompare(installed.Version, item.Version, out var comparison))
                return "verify";
            return comparison < 0 ? "update" : "installed";
        }
        return _foundPaths.ContainsKey(item.Id) ? "available" : "notfound";
    }

    private object BuildState()
    {
        var config = _storage.Config;
        return new
        {
            appVersion = AppConstants.AppVersion,
            connected = _connected,
            lastCheck = _lastCheck,
            generalStatus = _generalStatus,
            config = new
            {
                scanSteamOnStartup = config.ScanSteamOnStartup,
                checkCatalogOnStartup = config.CheckCatalogOnStartup,
                confirmBeforeInstallOrRemove = config.ConfirmBeforeInstallOrRemove,
                showTechnicalLogOnError = config.ShowTechnicalLogOnError,
                checkAppUpdateOnStartup = config.CheckAppUpdateOnStartup,
                notifyTranslationUpdates = config.NotifyTranslationUpdates,
                automaticBackup = config.AutomaticBackup,
            },
            games = _catalog.Translations.Select(item =>
            {
                _foundPaths.TryGetValue(item.Id, out var path);
                _storage.Installed.TryGetValue(item.Id, out var installed);
                _art.TryGetValue(item.Id, out var art);
                return new
                {
                    id = item.Id,
                    game = item.Game,
                    version = item.Version,
                    steamAppId = item.SteamAppId,
                    hasTranslation = item.HasTranslation,
                    description = item.Description,
                    changelog = item.Changelog,
                    releaseUrl = item.ReleaseUrl,
                    state = StateOf(item),
                    gamePath = path ?? installed?.GamePath ?? "",
                    installedVersion = installed?.Version ?? "",
                    sizeBytes = item.Assets.Sum(a => 0L),
                    // Artes próprias embutidas têm prioridade sobre a Steam
                    // (Lucidity saiu da loja e a arte de lá vem quebrada).
                    portraitUrl = item.Id.Contains("lucidity", StringComparison.OrdinalIgnoreCase)
                        ? "assets/cover-lucidity.jpg" : art.Portrait,
                    bannerUrl = item.Id.Contains("alice", StringComparison.OrdinalIgnoreCase)
                        ? "assets/banner-alice.jpg"
                        : item.Id.Contains("lucidity", StringComparison.OrdinalIgnoreCase)
                        ? "assets/banner-lucidity.jpg" : art.Banner,
                    modsSoon = item.EffectiveMods.Count == 0 && item.HasTranslation &&
                               item.Id.Contains("bioshock-2", StringComparison.OrdinalIgnoreCase),
                    mods = item.EffectiveMods.Select(mod => new
                    {
                        id = mod.Id,
                        name = mod.Name,
                        version = mod.Version,
                        description = mod.Description,
                        changelog = mod.Changelog,
                        sizeBytes = mod.SizeBytes,
                        available = mod.IsAvailable,
                        icon = mod.Id.Contains("conforto") ? "assets/mod-conforto.png"
                             : mod.Id.Contains("liberar") ? "assets/mod-liberar-tudo.png"
                             : ConfigPatchService.IsConfigPatch(mod) ? "assets/mod-metro-anti-travamento.png"
                             : "assets/tab-mods.png",
                        status = ConfigPatchService.IsConfigPatch(mod)
                            ? _configPatch.GetStatus()
                            : VampireModService.IsVampire(item) && path is not null
                            ? _vampireMods.GetStatus(path, mod) switch
                            {
                                VampireModService.ModStatus.Current => "current",
                                VampireModService.ModStatus.DifferentVersion => "different",
                                _ => "none",
                            }
                            : "none",
                    }).ToList(),
                };
            }).ToList(),
        };
    }

    private void PushState() =>
        SendToPage?.Invoke(JsonSerializer.Serialize(new { type = "state", state = BuildState() }));

    private void Progress(string title, string message, int? percent = null) =>
        SendToPage?.Invoke(JsonSerializer.Serialize(new { type = "progress", title, message, percent }));

    private void Done(string? message = null) =>
        SendToPage?.Invoke(JsonSerializer.Serialize(new { type = "done", message }));

    // Progresso síncrono: o Progress<T> do .NET entrega o aviso depois,
    // fora de ordem — o "100%" chegava DEPOIS do "done" e reabria a
    // caixinha já fechada, travando a tela. Aqui a ordem é a de chamada.
    private sealed class SyncProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value) => handler(value);
    }

    private void Toast(string message) =>
        SendToPage?.Invoke(JsonSerializer.Serialize(new { type = "toast", message }));

    // ---------- comandos da tela ----------
    public async Task HandleAsync(string json)
    {
        string cmd;
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
            cmd = root.TryGetProperty("cmd", out var c) ? c.GetString() ?? "" : "";
        }
        catch { return; }

        string Str(string name) => root.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
        try
        {
            switch (cmd)
            {
                case "ready":
                    PushState();
                    await StartupAsync();
                    break;
                case "scan": await ScanAsync(announce: true); break;
                case "installTranslation": await InstallTranslationAsync(Str("gameId")); break;
                case "installSelection":
                    await InstallSelectionAsync(Str("gameId"),
                        root.TryGetProperty("translation", out var tr) && tr.GetBoolean(),
                        root.GetProperty("modIds").EnumerateArray().Select(e => e.GetString() ?? "").ToList());
                    break;
                case "installMod": await InstallModsAsync(Str("gameId"), [Str("modId")]); break;
                case "installMods":
                    await InstallModsAsync(Str("gameId"),
                        root.GetProperty("modIds").EnumerateArray().Select(e => e.GetString() ?? "").ToList());
                    break;
                case "uninstallMod": await UninstallModsAsync(Str("gameId"), [Str("modId")]); break;
                case "verify": await VerifyAsync(Str("gameId")); break;
                case "restore": await RestoreAsync(Str("gameId"), uninstallOnly: false); break;
                case "uninstall": await RestoreAsync(Str("gameId"), uninstallOnly: true); break;
                case "locate": Locate(Str("gameId")); break;
                case "openFolder": OpenFolder(Str("path")); break;
                case "openBackups": OpenFolder(_storage.BackupRoot); break;
                case "openHubFolder": OpenFolder(_storage.Root); break;
                case "openUrl": OpenUrl(Str("url")); break;
                case "openSteam": OpenSteamStore(Str("steamAppId")); break;
                case "reportProblem": ReportProblem(Str("gameId")); break;
                case "steamValidate":
                    var item = Find(Str("gameId"));
                    if (item is not null && !string.IsNullOrWhiteSpace(item.SteamAppId))
                        SteamService.Validate(item.SteamAppId);
                    break;
                case "setConfig": SetConfig(Str("key"), root.TryGetProperty("value", out var val) && val.GetBoolean()); break;
                case "clearCoverCache":
                    _art.Clear();
                    Toast("Cache de capas limpo. Elas baixam de novo sozinhas.");
                    _ = ResolveArtAsync();
                    break;
                case "showLog":
                    string logText;
                    lock (_log) logText = _log.Count == 0 ? "Nada registrado nesta sessão ainda." : string.Join(Environment.NewLine, _log);
                    ShowMessage?.Invoke("Registro do BR Patch Hub", logText);
                    break;
            }
        }
        catch (Exception ex)
        {
            Log($"Erro no comando {cmd}: {ex.Message}");
            Done();
            Toast("Algo deu errado: " + ex.Message);
            if (_storage.Config.ShowTechnicalLogOnError)
                ShowMessage?.Invoke("BR Patch Hub — algo deu errado", ex.Message);
            PushState();
        }
    }

    private Translation? Find(string id) =>
        _catalog.Translations.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private async Task StartupAsync()
    {
        if (_storage.Config.CheckCatalogOnStartup)
        {
            try
            {
                var fresh = await _online.RefreshCatalogAsync();
                EnsureVampire(fresh);
                ConfigPatchService.EnsureMetroMod(fresh);
                _catalog = fresh;
                _connected = true;
                Log("Catálogo online atualizado.");
            }
            catch (Exception ex)
            {
                _connected = false;
                Log($"Sem catálogo online ({ex.Message}); usando o guardado.");
            }
        }
        if (_storage.Config.ScanSteamOnStartup) await ScanAsync(announce: false);
        else PushState();
        _ = ResolveArtAsync();
        if (_storage.Config.CheckAppUpdateOnStartup) _ = CheckAppUpdateAsync();
    }

    // Auto-atualização: nesta versão de teste ela NÃO se troca pela oficial
    // (SuppressSelfUpdate); só registra. Publicando, o mecanismo é o mesmo
    // do Hub: baixa o exe novo, confere SHA-256 e troca com UpdateInstaller.
    private async Task CheckAppUpdateAsync()
    {
        var manifest = await _online.CheckAppUpdateAsync();
        if (manifest is null) return;
        Log($"Atualização do app disponível: v{manifest.Version}.");
        if (AppConstants.SuppressSelfUpdate)
        {
            Log("Versão de teste: atualização automática bloqueada, nada foi trocado.");
            return;
        }
        if (ConfirmDialog?.Invoke("Atualização do BR Patch Hub",
                $"Saiu a versão {manifest.Version}. Atualizar agora? O Hub se troca sozinho e reabre.") != true)
            return;
        try
        {
            Progress("Atualizando o BR Patch Hub", "Baixando a versão nova...",
                null);
            var downloaded = await _online.DownloadUpdateAsync(manifest, _storage.Root,
                new SyncProgress(p => Progress("Atualizando o BR Patch Hub", p.Message, p.Percent)),
                CancellationToken.None);
            UpdateInstaller.Start(downloaded, Environment.ProcessPath!, manifest.Sha256);
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            Done();
            Toast("Não foi possível atualizar o app: " + ex.Message);
        }
    }

    private async Task ScanAsync(bool announce)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (announce) Progress("Escanear Jogos", "Escaneando bibliotecas Steam...");
            await Task.Run(() =>
            {
                _foundPaths.Clear();
                foreach (var item in _catalog.Translations)
                {
                    var path = SteamService.FindGame(item);
                    if (path is null && _storage.Config.GamePaths.TryGetValue(item.Id, out var manual) &&
                        IsValidGameFolder(item, manual))
                        path = manual;
                    if (path is not null) _foundPaths[item.Id] = path;
                }
            });
            ReconcileUninstalledGames();
            await ReconcileHealthAsync();
            _storage.Config.LastCatalogCheck = DateTimeOffset.Now;
            _storage.SaveConfig();
            _lastCheck = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            var updates = _catalog.Translations.Any(t => StateOf(t) == "update");
            _generalStatus = updates && _storage.Config.NotifyTranslationUpdates
                ? "Há atualizações disponíveis" : "Tudo atualizado!";
            Log("Escaneamento concluído.");
            PushState();
            if (announce) Done("Escaneamento concluído.");
        }
        finally { _busy = false; }
    }

    private void ReconcileUninstalledGames()
    {
        var changed = false;
        foreach (var item in _catalog.Translations)
        {
            if (!_storage.Installed.ContainsKey(item.Id) || _foundPaths.ContainsKey(item.Id)) continue;
            _storage.Installed.Remove(item.Id);
            _storage.Config.GamePaths.Remove(item.Id);
            Log($"Jogo desinstalado detectado; registro antigo removido: {item.Game}. Backups físicos preservados.");
            changed = true;
        }
        if (changed) { _storage.SaveInstalled(); _storage.SaveConfig(); }
    }

    private async Task ReconcileHealthAsync()
    {
        _verificationRequired.Clear();
        foreach (var item in _catalog.Translations.Where(t => t.HasTranslation))
        {
            if (!_storage.Installed.ContainsKey(item.Id)) continue;
            var health = await _translations.GetInstallationHealthAsync(item.Id);
            if (health == InstallationHealth.OriginalRestored)
            {
                _storage.Installed.Remove(item.Id);
                _storage.SaveInstalled();
                Log($"Arquivos originais já restaurados; registro removido: {item.Game}.");
            }
            else if (health == InstallationHealth.Modified)
                _verificationRequired.Add(item.Id);
        }
    }

    private static bool IsValidGameFolder(Translation item, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return false;
        if (item.ExecutableHints.Count == 0) return true;
        foreach (var hint in item.ExecutableHints.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var normalized = hint.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
            if (File.Exists(Path.Combine(path, normalized))) return true;
            try
            {
                if (Directory.EnumerateFiles(path, Path.GetFileName(normalized), SearchOption.AllDirectories).Any())
                    return true;
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        return false;
    }

    // Capa automática da Steam, sempre atual: assets da loja
    // (IStoreBrowseService/GetItems) + header_image do appdetails.
    private async Task ResolveArtAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"BR-Patch-Hub/{AppConstants.AppVersion}");
        foreach (var item in _catalog.Translations)
        {
            if (string.IsNullOrWhiteSpace(item.SteamAppId)) continue;
            try
            {
                var assets = await StoreAssetsAsync(client, item.SteamAppId);
                string? Pick(params string[] keys) =>
                    keys.Select(k => assets.GetValueOrDefault(k)).FirstOrDefault(u => u is not null);
                var portrait = Pick("library_capsule_2x", "library_capsule")
                    ?? $"https://cdn.cloudflare.steamstatic.com/steam/apps/{item.SteamAppId}/library_600x900_2x.jpg";
                var banner = Pick("library_hero_2x", "library_hero", "header_2x", "header", "main_capsule_2x", "main_capsule")
                    ?? $"https://cdn.cloudflare.steamstatic.com/steam/apps/{item.SteamAppId}/library_hero.jpg";
                _art[item.Id] = (portrait, banner);
            }
            catch { /* a tela tem reserva própria */ }
        }
        PushState();
    }

    private static async Task<Dictionary<string, string>> StoreAssetsAsync(HttpClient client, string steamAppId)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!long.TryParse(steamAppId, out var appId) || appId <= 0) return result;
        var input = "{\"ids\":[{\"appid\":" + appId +
            "}],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_assets\":true}}";
        var json = await client.GetStringAsync(
            $"https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json={Uri.EscapeDataString(input)}");
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("response", out var response)) return result;
        if (!response.TryGetProperty("store_items", out var items) ||
            items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0) return result;
        if (!items[0].TryGetProperty("assets", out var assets)) return result;
        if (!assets.TryGetProperty("asset_url_format", out var formatElement)) return result;
        var format = formatElement.GetString();
        if (string.IsNullOrWhiteSpace(format) || !format.Contains("${FILENAME}") ||
            format.Contains("://") || format.Contains("..")) return result;
        foreach (var property in assets.EnumerateObject())
        {
            var file = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            if (string.IsNullOrWhiteSpace(file) || file.Contains("://") || file.Contains("..")) continue;
            var url = "https://shared.akamai.steamstatic.com/store_item_assets/" +
                      format.Replace("${FILENAME}", file);
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
                uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase))
                result[property.Name] = url;
        }
        return result;
    }

    // ---------- operações ----------
    private bool EnsureGameClosed(Translation item, string? gamePath)
    {
        var running = GameProcessService.FindRunning(item, gamePath);
        if (running is null) return true;
        Toast($"Feche o jogo antes de continuar ({running}).");
        return false;
    }

    private async Task InstallTranslationAsync(string gameId)
    {
        var item = Find(gameId);
        if (item is null || _busy) return;
        _busy = true;
        try { if (await InstallTranslationCoreAsync(item)) Done($"Tradução de {item.Game} instalada!"); }
        finally { _busy = false; PushState(); }
    }

    // Núcleo sem trava própria: quem chama segura o _busy (instalação
    // combinada tradução + mods roda um depois do outro, sem se bloquear).
    private async Task<bool> InstallTranslationCoreAsync(Translation item)
    {
        if (!_foundPaths.TryGetValue(item.Id, out var gamePath))
        {
            Toast("Jogo não encontrado. Localize a pasta manualmente primeiro.");
            return false;
        }
        if (!EnsureGameClosed(item, gamePath)) return false;
        Progress($"Instalando {item.Game}", "Preparando...");
        await _translations.InstallAsync(item, gamePath,
            new SyncProgress(p => Progress($"Instalando {item.Game}", p.Message, p.Percent)),
            CancellationToken.None);
        _verificationRequired.Remove(item.Id);
        Log($"Tradução instalada: {item.Game} v{item.Version}.");
        return true;
    }

    // Só tradução, só mods ou os dois juntos (ex.: Metro tradução + patch).
    private async Task InstallSelectionAsync(string gameId, bool translation, List<string> modIds)
    {
        var item = Find(gameId);
        if (item is null || _busy) return;
        if (!translation && modIds.Count == 0) { Toast("Marque a tradução ou pelo menos um mod."); return; }
        _busy = true;
        try
        {
            var done = new List<string>();
            if (translation && item.HasTranslation)
            {
                if (!await InstallTranslationCoreAsync(item)) return;
                done.Add("tradução");
            }
            if (modIds.Count > 0)
            {
                if (!await InstallModsCoreAsync(item, modIds)) return;
                done.Add(modIds.Count == 1 ? "mod" : $"{modIds.Count} mods");
            }
            Done($"Instalado: {string.Join(" + ", done)} de {item.Game}!");
        }
        finally { _busy = false; PushState(); }
    }

    private async Task InstallModsAsync(string gameId, List<string> modIds)
    {
        var item = Find(gameId);
        if (item is null || _busy) return;
        _busy = true;
        try
        {
            if (await InstallModsCoreAsync(item, modIds)) Done("Mods instalados!");
        }
        finally { _busy = false; PushState(); }
    }

    private async Task<bool> InstallModsCoreAsync(Translation item, List<string> modIds)
    {
        if (!_foundPaths.TryGetValue(item.Id, out var gamePath))
        {
            Toast("Jogo não encontrado. Localize a pasta manualmente primeiro.");
            return false;
        }
        if (!EnsureGameClosed(item, gamePath)) return false;
        foreach (var mod in item.EffectiveMods.Where(m => modIds.Contains(m.Id, StringComparer.OrdinalIgnoreCase)))
        {
            if (ConfigPatchService.IsConfigPatch(mod))
            {
                Progress($"Instalando {mod.Name}", "Ligando o V-Sync com backup da configuração...");
                await _configPatch.VerifyPackageAsync(mod, CancellationToken.None);
                var changed = await Task.Run(() => _configPatch.Apply());
                Log($"Mod instalado: {mod.Name} v{mod.Version} ({changed} perfil(is) alterado(s)).");
                ShowMessage?.Invoke(mod.Name,
                    "Patch aplicado! Abra o jogo pela Steam. Se ele perguntar sobre modo de segurança, clique em Não.\n\n" +
                    "Se já estiver travado nessa parte, reinicie o capítulo Bandits pelo menu Capítulos e fique olhando a conversa dos refugiados até ela acabar.");
                continue;
            }
            if (!mod.IsAvailable)
            {
                Toast($"{mod.Name} ainda está indisponível: o pacote dele ainda não foi publicado no GitHub.");
                continue;
            }
            var renameMelonLoader = false;
            if (VampireModService.MelonLoaderPresent(gamePath))
            {
                renameMelonLoader = ConfirmDialog?.Invoke("MelonLoader detectado",
                    "Foi encontrado o MelonLoader (version.dll) na pasta do jogo. " +
                    "Ele pode conflitar com os mods do Hub. Renomear para version.dll.melonloader-backup " +
                    "(com backup, dá para voltar) e continuar?") == true;
                if (!renameMelonLoader) { Done("Instalação cancelada."); return false; }
            }
            Progress($"Instalando {mod.Name}", "Preparando...");
            await _vampireMods.InstallAsync(item, mod, gamePath, renameMelonLoader,
                new SyncProgress(p => Progress($"Instalando {mod.Name}", p.Message, p.Percent)),
                CancellationToken.None);
            Log($"Mod instalado: {mod.Name} v{mod.Version}.");
        }
        return true;
    }

    private async Task UninstallModsAsync(string gameId, List<string> modIds)
    {
        var item = Find(gameId);
        if (item is null || _busy) return;
        if (!_foundPaths.TryGetValue(item.Id, out var gamePath))
        {
            Toast("Jogo não encontrado.");
            return;
        }
        if (!EnsureGameClosed(item, gamePath)) return;
        _busy = true;
        try
        {
            foreach (var mod in item.EffectiveMods.Where(m => modIds.Contains(m.Id, StringComparer.OrdinalIgnoreCase)))
            {
                if (ConfigPatchService.IsConfigPatch(mod))
                {
                    Progress($"Desinstalando {mod.Name}", "Voltando o V-Sync ao valor de antes...");
                    await Task.Run(() => _configPatch.Restore());
                    Log($"Mod desinstalado: {mod.Name}.");
                    continue;
                }
                Progress($"Desinstalando {mod.Name}", "Removendo com backup...");
                await _vampireMods.UninstallAsync(item, mod, gamePath,
                    new SyncProgress(p => Progress($"Desinstalando {mod.Name}", p.Message, p.Percent)),
                    CancellationToken.None);
                Log($"Mod desinstalado: {mod.Name}.");
            }
            Done("Mod desinstalado.");
        }
        finally { _busy = false; PushState(); }
    }


    private async Task VerifyAsync(string gameId)
    {
        var item = Find(gameId);
        if (item is null || _busy) return;
        _busy = true;
        try
        {
            Progress($"Verificando {item.Game}", "Conferindo arquivos...");
            string result;
            if (VampireModService.IsVampire(item))
            {
                result = _foundPaths.TryGetValue(item.Id, out var path)
                    ? string.Join(Environment.NewLine, _vampireMods.Verify(item, path))
                    : "Jogo não encontrado.";
            }
            else if (!_storage.Installed.TryGetValue(item.Id, out var installed))
            {
                result = "Esta tradução ainda não está instalada.";
                if (item.EffectiveMods.Any(ConfigPatchService.IsConfigPatch))
                    result += Environment.NewLine + _configPatch.VerifyLine();
            }
            else
            {
                var problems = 0;
                await Task.Run(async () =>
                {
                    for (var i = 0; i < installed.Files.Count; i++)
                    {
                        var file = installed.Files[i];
                        var path = Path.Combine(installed.GamePath, file.RelativePath);
                        if (!File.Exists(path) ||
                            !string.Equals(await FileTools.Sha256Async(path), file.InstalledHash,
                                StringComparison.OrdinalIgnoreCase))
                            problems++;
                        Progress($"Verificando {item.Game}",
                            $"Verificando arquivo {i + 1} de {installed.Files.Count}",
                            (i + 1) * 100 / Math.Max(1, installed.Files.Count));
                    }
                });
                result = problems == 0
                    ? "Todos os arquivos da tradução estão corretos."
                    : $"Foram encontrados {problems} arquivo(s) alterado(s), ausente(s) ou incompatível(is). Use Verificar e reparar no botão principal.";
                if (item.EffectiveMods.Any(ConfigPatchService.IsConfigPatch))
                    result += Environment.NewLine + _configPatch.VerifyLine();
            }
            Done();
            ShowMessage?.Invoke("Verificação concluída", result);
        }
        finally { _busy = false; }
    }

    // Restaurar/Desinstalar remove TUDO do jogo: tradução + todos os mods
    // instalados pelo Hub (config-patch e DLLs), voltando ao original.
    // Tenta cada componente mesmo se outro falhar, e só avisa no fim.
    private async Task RestoreAsync(string gameId, bool uninstallOnly)
    {
        var item = Find(gameId);
        if (item is null || _busy) return;
        var gamePath = _foundPaths.GetValueOrDefault(item.Id) ??
                       _storage.Installed.GetValueOrDefault(item.Id)?.GamePath ??
                       _storage.InstalledMods.Values.FirstOrDefault(r =>
                           r.GameId.Equals(item.Id, StringComparison.OrdinalIgnoreCase) &&
                           !string.IsNullOrWhiteSpace(r.GamePath))?.GamePath;
        if (!EnsureGameClosed(item, gamePath)) return;
        _busy = true;
        try
        {
            Progress(uninstallOnly ? $"Desinstalando {item.Game}" : $"Restaurando {item.Game}", "Preparando...");
            var notes = new List<string>();
            var errors = new List<string>();

            // Mods primeiro: se a tradução der problema, os mods já saíram.
            foreach (var mod in item.EffectiveMods.Where(ConfigPatchService.IsConfigPatch))
            {
                if (_configPatch.GetStatus() != "current" && !_configPatch.HasBackup()) continue;
                try
                {
                    Progress($"Removendo {mod.Name}", "Voltando o V-Sync ao valor de antes...");
                    await Task.Run(() => _configPatch.Restore());
                    notes.Add($"{mod.Name} removido (V-Sync voltou ao valor de antes).");
                    Log($"Mod removido: {mod.Name}.");
                }
                catch (Exception ex) { errors.Add($"{mod.Name}: {ex.Message}"); }
            }
            var dllMods = item.EffectiveMods
                .Where(m => !ConfigPatchService.IsConfigPatch(m) && gamePath is not null &&
                            (_vampireMods.GetStatus(gamePath, m) != VampireModService.ModStatus.NotInstalled ||
                             _storage.FindModRecord(item.Id, m.Id) is not null))
                .ToList();
            foreach (var mod in dllMods)
            {
                try
                {
                    await _vampireMods.UninstallAsync(item, mod, gamePath!,
                        new SyncProgress(p => Progress($"Removendo {mod.Name}", p.Message, p.Percent)),
                        CancellationToken.None);
                    Log($"Mod removido: {mod.Name}.");
                }
                catch (Exception ex) { errors.Add($"{mod.Name}: {ex.Message}"); }
            }
            if (item.HasTranslation && _storage.Installed.ContainsKey(item.Id))
            {
                try
                {
                    var result = await _translations.RemoveAsync(item,
                        new SyncProgress(p => Progress($"Restaurando {item.Game}", p.Message, p.Percent)),
                        CancellationToken.None);
                    if (result.RequiresSteamRestore)
                        notes.Add("Alguns arquivos precisarão da verificação da Steam.");
                    Log($"Tradução removida/restaurada: {item.Game}.");
                }
                catch (Exception ex) { errors.Add($"Tradução: {ex.Message}"); }
            }
            _verificationRequired.Remove(item.Id);
            if (errors.Count > 0)
                throw new InvalidOperationException(
                    "Parte da remoção não concluiu: " + string.Join(" ", errors));
            Done((uninstallOnly ? "Desinstalado: tradução e mods removidos." : "Jogo restaurado ao original.") +
                 (notes.Count > 0 ? " " + string.Join(" ", notes) : ""));
        }
        finally { _busy = false; PushState(); }
    }

    private void Locate(string gameId)
    {
        var item = Find(gameId);
        if (item is null) return;
        var folder = PickFolder?.Invoke();
        if (string.IsNullOrWhiteSpace(folder)) return;
        if (!IsValidGameFolder(item, folder))
        {
            Toast("Essa pasta não parece ser a do jogo (executável não encontrado nela).");
            return;
        }
        _storage.Config.GamePaths[item.Id] = folder;
        _storage.SaveConfig();
        _foundPaths[item.Id] = folder;
        Log($"Jogo localizado manualmente: {item.Game} em {folder}.");
        Toast($"{item.Game} localizado!");
        PushState();
    }

    private void SetConfig(string key, bool value)
    {
        var config = _storage.Config;
        switch (key)
        {
            case "scanSteamOnStartup": config.ScanSteamOnStartup = value; break;
            case "checkCatalogOnStartup": config.CheckCatalogOnStartup = value; break;
            case "confirmBeforeInstallOrRemove": config.ConfirmBeforeInstallOrRemove = value; break;
            case "showTechnicalLogOnError": config.ShowTechnicalLogOnError = value; break;
            case "checkAppUpdateOnStartup": config.CheckAppUpdateOnStartup = value; break;
            case "notifyTranslationUpdates": config.NotifyTranslationUpdates = value; break;
            case "automaticBackup": config.AutomaticBackup = value; break;
            default: return;
        }
        _storage.SaveConfig();
        Log($"Configuração {key} = {value}.");
    }

    private void ReportProblem(string gameId)
    {
        var item = Find(gameId);
        var repo = item?.ReleaseUrl;
        var url = !string.IsNullOrWhiteSpace(repo) && repo.Contains("github.com")
            ? repo.TrimEnd('/') + "/issues"
            : AppConstants.OfficialRepositoryUrl + "/issues";
        OpenUrl(url);
    }

    private static void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    // Abre a página do jogo no app da Steam; sem Steam instalada,
    // cai para a página da loja no navegador.
    private static void OpenSteamStore(string? steamAppId)
    {
        if (!long.TryParse(steamAppId, out var appId) || appId <= 0) return;
        try
        {
            Process.Start(new ProcessStartInfo($"steam://store/{appId}") { UseShellExecute = true });
        }
        catch
        {
            OpenUrl($"https://store.steampowered.com/app/{appId}");
        }
    }

    private static void OpenUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}

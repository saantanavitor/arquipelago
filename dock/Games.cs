using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Arquipelago;

sealed record Game(string Name, string Folder, string Launch, string IconFrom, long Last)
{
    /// <summary>Posto na lista por você. Folder é a pasta do programa, que pode ter mais de um jogo; por isso quem identifica é o Launch.</summary>
    public bool Mine { get; init; }
    public string Exe { get; init; }
    public string Id => Mine ? Launch : Folder;
}

/// <summary>Jogos instalados e o jogo aberto. Só lê arquivos do PC e o caminho do programa dono da janela; nunca toca no jogo.</summary>
static class Games
{
    public static List<Game> All { get; private set; } = new();

    static readonly string[] Places = { @"\steamapps\common\", @"\Epic Games\", @"\XboxGames\", @"\Riot Games\", @"\GOG Games\", @"\GOG Galaxy\Games\", @"\Ubisoft Game Launcher\games\", @"\Games\", @"\Jogos\" };
    // Lojas, complementos e programas que moram nas mesmas pastas.
    static readonly Regex Not = new(@"launcher\\|^(steam|steamwebhelper|epicgameslauncher|galaxyclient.*|battle\.net|riotclient.*|wallpaper(32|64)|ui32|soundpad|blish.*|godot.*|blender.*|unrealeditor.*|aseprite|obs(32|64)|unins.*|.*uninstall.*|.*crash(report|handler).*|easyanticheat.*|.*setup)$", RegexOptions.IgnoreCase);

    /// <summary>Pasta do jogo, ou nulo quando o programa não é um jogo.</summary>
    public static string FolderOf(string exe)
    {
        if (string.IsNullOrEmpty(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        if (exe.Contains(@"\Epic Games\Launcher\", StringComparison.OrdinalIgnoreCase) || Not.IsMatch(Path.GetFileNameWithoutExtension(exe))) return null;
        foreach (var p in Places)
        {
            int i = exe.IndexOf(p, StringComparison.OrdinalIgnoreCase); if (i < 0) continue;
            int end = exe.IndexOf('\\', i + p.Length); if (end > 0) return exe[..end];
        }
        return null;
    }

    public static Game Of(string exe)
    {
        // Um iniciador posto na lista abre o jogo, mas não é o jogo.
        if (!string.IsNullOrEmpty(exe) && !Path.GetFileNameWithoutExtension(exe).Contains("launcher", StringComparison.OrdinalIgnoreCase) && Mine.FirstOrDefault(g => exe.Equals(g.Exe, StringComparison.OrdinalIgnoreCase)) is { } own) return own;
        if (FolderOf(exe) is not { } dir) return null;
        if (All.FirstOrDefault(g => g.Folder.Equals(dir, StringComparison.OrdinalIgnoreCase)) is { } known) return known;
        return new Game(Path.GetFileName(dir), dir, exe, exe, 0);
    }

    static string Field(string acf, string k) => Regex.Match(acf, $"\"{k}\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase).Groups[1].Value;

    public static void Load(IReadOnlyList<Entry> index)
    {
        Index = index; var o = new List<Game>();
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (k?.GetValue("SteamPath") is string steam)
                foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(steam, @"steamapps\libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\""))
                {
                    string apps = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
                    if (!Directory.Exists(apps)) continue;
                    foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                        try
                        {
                            string t = File.ReadAllText(f), name = Field(t, "name"), id = Field(t, "appid"), dir = Path.Combine(apps, "common", Field(t, "installdir"));
                            if (Regex.IsMatch(name, "Redistributable|Proton|Steam Linux|Dedicated Server|SDK|Soundtrack|Wallpaper Engine", RegexOptions.IgnoreCase) || !Directory.Exists(dir)) continue;
                            long.TryParse(Field(t, "LastPlayed"), out long last);
                            using var u = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {id}");
                            o.Add(new Game(name.Trim(), dir, "steam://rungameid/" + id, u?.GetValue("DisplayIcon") as string, last));
                        }
                        catch { }
                }
        }
        catch { }
        foreach (var e in index)
        {
            if (FolderOf(e.Target) is not { } dir || dir.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase) || o.Any(g => g.Folder.Equals(dir, StringComparison.OrdinalIgnoreCase))) continue;
            long last = 0; try { last = new DateTimeOffset(Directory.GetLastWriteTimeUtc(dir)).ToUnixTimeSeconds(); } catch { }
            o.Add(new Game(e.Name, dir, @"shell:AppsFolder\" + e.Id, e.Target, last));
        }
        All = o;
    }

    /// <summary>O que aparece no painel: os reconhecidos menos os tirados, mais os seus.</summary>
    public static IEnumerable<Game> Recent => All.Where(g => !Memory.Gone.Contains(g.Folder)).Concat(Mine).OrderByDescending(g => Math.Max(g.Last, Memory.Played(g.Id)));
    public static IEnumerable<Game> Hidden => All.Where(g => Memory.Gone.Contains(g.Folder)).OrderBy(g => g.Name);
    static IEnumerable<Game> Mine => Memory.Own.Select(o => new Game(o.Name, Path.GetDirectoryName(o.Exe ?? "") is { Length: > 0 } d ? d : o.Launch, o.Launch, o.Launch, o.Added) { Mine = true, Exe = o.Exe });
    public static IReadOnlyList<Entry> Index { get; private set; } = Array.Empty<Entry>();
    public static event Action Changed;

    /// <summary>Tira da lista. O jogo continua instalado e, se abrir, ainda liga o modo Jogo.</summary>
    public static void Remove(Game g) { if (g.Mine) Memory.Own.RemoveAll(o => o.Launch == g.Launch); else Memory.Gone.Add(g.Folder); Memory.Save(); Changed?.Invoke(); }
    public static void Restore(Game g) { Memory.Gone.Remove(g.Folder); Memory.Save(); Changed?.Invoke(); }
    public static void Add(Entry e) => Add(e.Name, @"shell:AppsFolder\" + e.Id, e.Target, e.Id);
    public static void AddFile(string file) => Add(Path.GetFileNameWithoutExtension(file), file, Target(file), null);
    static void Add(string name, string launch, string exe, string id)
    {
        if (exe != null && !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = null;
        string dir = FolderOf(exe);
        // Já é reconhecido: basta voltar para a lista.
        if (All.FirstOrDefault(g => g.Launch == launch || g.Launch == id || dir != null && g.Folder.Equals(dir, StringComparison.OrdinalIgnoreCase)) is { } known) { Restore(known); return; }
        if (!Memory.Own.Any(o => o.Launch.Equals(launch, StringComparison.OrdinalIgnoreCase))) Memory.Own.Add(new() { Name = name, Launch = launch, Exe = exe, Added = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
        Memory.Save(); Changed?.Invoke();
    }
    /// <summary>O programa por trás de um atalho.</summary>
    static string Target(string file)
    {
        if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
        try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); return (string)s.CreateShortcut(file).TargetPath; } catch { return null; }
    }

    static readonly Dictionary<IntPtr, string> exes = new();
    /// <summary>O jogo com janela aberta agora, com a janela e o programa dele.</summary>
    public static (Game game, IntPtr window, string exe)? Open(List<IntPtr> windows)
    {
        foreach (var gone in exes.Keys.Except(windows).ToList()) exes.Remove(gone);
        foreach (var h in windows)
        {
            if (!exes.TryGetValue(h, out var exe)) exes[h] = exe = Native.ExeOf(h);
            if (Of(exe) is { } g) return (g, h, exe);
        }
        return null;
    }
}

/// <summary>O que os modos lembram entre uma vez e outra, em modos.json.</summary>
static class Memory
{
    public sealed class OwnGame { public string Name { get; set; } public string Launch { get; set; } public string Exe { get; set; } public long Added { get; set; } }
    sealed class Data { public Dictionary<string, long> Games { get; set; } = new(StringComparer.OrdinalIgnoreCase); public HashSet<string> Hidden { get; set; } = new(); public List<OwnGame> Mine { get; set; } = new(); }
    static readonly string FilePath = Path.Combine(Apps.Dir, "modos.json");
    /// <summary>Nos testes nada é gravado.</summary>
    public static bool ReadOnly;
    static Data data;
    static Data D { get { if (data == null) { try { if (!ReadOnly) data = JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)); } catch { } data ??= new(); data.Games = new(data.Games ?? new(), StringComparer.OrdinalIgnoreCase); data.Hidden = new(data.Hidden ?? new(), StringComparer.OrdinalIgnoreCase); data.Mine = (data.Mine ?? new()).Where(o => !string.IsNullOrEmpty(o?.Name) && !string.IsNullOrEmpty(o.Launch)).ToList(); } return data; } }
    public static HashSet<string> Gone => D.Hidden;
    public static List<OwnGame> Own => D.Mine;
    public static void Save() { if (ReadOnly) return; try { Directory.CreateDirectory(Apps.Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(D)); } catch { } }
    public static long Played(string folder) => D.Games.GetValueOrDefault(folder);
    public static void Play(string folder) { D.Games[folder] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); Save(); }
}

enum Mode { Livre, Jogo, Trabalho }

/// <summary>Em que modo o painel está. Um jogo aberto liga o modo Jogo; quando ele fecha, volta o modo de antes.</summary>
sealed class Modes
{
    public Mode Now { get; private set; } = Mode.Livre;
    public Game Playing { get; private set; }
    public string Exe { get; private set; }
    public DateTime Since { get; private set; }
    public event Action Changed;
    Mode before; DateTime? missing;
    // Iniciadores fecham e abrem outra janela: espera um pouco antes de dar o jogo por encerrado.
    static readonly TimeSpan Grace = TimeSpan.FromSeconds(8);

    /// <summary>Escolha feita à mão: vale até o próximo jogo abrir ou este fechar.</summary>
    public void Choose(Mode m) { if (Now == m) return; Now = m; if (Playing == null) before = m; Changed?.Invoke(); }

    public void See(Game g, string exe, DateTime now)
    {
        if (g != null)
        {
            missing = null;
            bool same = Playing != null && Playing.Folder.Equals(g.Folder, StringComparison.OrdinalIgnoreCase);
            if (same) { Exe = exe; return; }
            bool first = Playing == null;
            if (first) before = Now;
            Playing = g; Exe = exe; Since = now; Now = Mode.Jogo;
            Changed?.Invoke();
        }
        else if (Playing != null)
        {
            missing ??= now;
            if (now - missing < Grace) return;
            Playing = null; Exe = null; missing = null; Now = before;
            Changed?.Invoke();
        }
    }
}

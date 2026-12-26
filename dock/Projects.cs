using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Arquipelago;

/// <summary>Uma pasta em que você trabalha. Slot é o endereço local dela no DeepSeek; Started, se já teve conversa lá.</summary>
sealed class Project
{
    public string Name { get; set; }
    public string Folder { get; set; }
    public int Slot { get; set; } = -1;
    public bool Started { get; set; }
}

/// <summary>Os projetos do modo Trabalho, guardados em projetos.json.</summary>
static class Projects
{
    static readonly string FilePath = Path.Combine(Apps.Dir, "projetos.json");
    public static bool ReadOnly; // testes e fotos não tocam no arquivo
    static List<Project> all;
    public static event Action Changed;

    public static List<Project> All
    {
        get
        {
            if (all != null) return all;
            try { if (!ReadOnly && File.Exists(FilePath)) all = JsonSerializer.Deserialize<List<Project>>(File.ReadAllText(FilePath)).Where(p => !string.IsNullOrWhiteSpace(p?.Folder)).ToList(); } catch { }
            all ??= ReadOnly ? new() : Found(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)).Select(d => new Project { Name = Path.GetFileName(d), Folder = d }).ToList();
            foreach (var p in all) Seat(p);
            return all;
        }
    }

    /// <summary>Na primeira vez, as pastas com cara de projeto, da mais recente para a mais antiga.</summary>
    public static List<string> Found(string root)
    {
        try
        {
            return Directory.GetDirectories(root).Where(d => Directory.Exists(Path.Combine(d, ".git")) || File.Exists(Path.Combine(d, "CLAUDE.md")) || File.Exists(Path.Combine(d, "AGENTS.md")))
                .OrderByDescending(Directory.GetLastWriteTimeUtc).Take(8).ToList();
        }
        catch { return new(); }
    }

    static void Seat(Project p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) p.Name = Path.GetFileName(p.Folder.TrimEnd('\\'));
        if (p.Slot >= 0 && p.Slot < DeepSeek.Slots && !all.Any(o => o != p && o.Slot == p.Slot)) return;
        // O endereço sai do nome da pasta: um projeto novo não herda a conversa de um que foi tirado da lista.
        int from = p.Folder.ToUpperInvariant().Aggregate(7, (h, c) => (h * 31 + c) & 0xFFFFFF) % DeepSeek.Slots;
        p.Slot = Enumerable.Range(0, DeepSeek.Slots).Select(i => (from + i) % DeepSeek.Slots).Except(all.Where(o => o != p).Select(o => o.Slot)).DefaultIfEmpty(0).First(); p.Started = false;
    }

    public static void Save() { if (!ReadOnly) Apps.Save(FilePath, JsonSerializer.Serialize(All, new JsonSerializerOptions { WriteIndented = true })); Changed?.Invoke(); }
    public static Project Add(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (All.FirstOrDefault(p => p.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)) is { } has) return has;
        var n = new Project { Folder = folder, Name = Path.GetFileName(folder) }; All.Add(n); Seat(n); Save(); return n;
    }
    public static void Rename(Project p, string name) { if (string.IsNullOrWhiteSpace(name)) return; p.Name = name.Trim(); Save(); }
    /// <summary>Tira da lista. A pasta e as conversas ficam onde estão.</summary>
    public static void Remove(Project p) { All.Remove(p); Save(); }

    public static void Pick()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Escolha a pasta do projeto", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (d.ShowDialog() == true) Add(d.FolderName);
    }

    static bool Missing(Project p) { if (Directory.Exists(p.Folder)) return false; Toast.Say($"A pasta de {p.Name} não existe mais", "\uE783"); return true; }

    /// <summary>Link do próprio app do Claude: conversa nova no Code, já nesta pasta.</summary>
    public static string ClaudeLink(Project p) => "claude://code/new?folder=" + Uri.EscapeDataString(p.Folder);
    public static void OpenClaude(Project p) { if (!Missing(p)) BarView.Run(ClaudeLink(p)); }

    static bool opening;
    public static async void OpenDeepSeek(Project p)
    {
        if (opening || Missing(p)) return;
        opening = true; try { if (!DeepSeek.Running) Toast.Say("Abrindo o DeepSeek…", "\uE943"); if (await DeepSeek.Open(p) is { } no) Toast.Say(no, "\uE783"); } finally { opening = false; }
    }
}

/// <summary>Trocar o nome de um projeto.</summary>
sealed class RenamePanel : Panel
{
    public RenamePanel(Project p) : base("nome", new StackPanel(), 320)
    {
        var t = Look.Input(15); t.Text = p.Name; t.MaxLength = 40; var l = Look.Label("Nome do projeto", 13, true, Look.Dim); l.Margin = new Thickness(3, 0, 0, 7);
        var s = (StackPanel)Card.Child; s.Children.Add(l); s.Children.Add(new Border { Background = Look.B(255, 255, 255, 16), CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 8, 9, 8), Child = t });
        t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Projects.Rename(p, t.Text); Shut(); } };
        Loaded += (_, _) => { t.Focus(); t.SelectAll(); };
    }
}

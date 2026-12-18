using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScriptWorkbench.Core.Schema;

public sealed class SetupCategory
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("directives")] public List<string> Directives { get; set; } = new();
}

public sealed class DirectiveInfo
{
    [JsonIgnore] public string Name { get; set; } = "";
    [JsonPropertyName("topic")] public string Topic { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("required")] public bool Required { get; set; }
    [JsonPropertyName("values")] public List<string> Values { get; set; } = new();
    [JsonPropertyName("default")] public string Default { get; set; } = "";
    /// <summary>bool, enum, text, file, dir, color, int</summary>
    [JsonPropertyName("kind")] public string Kind { get; set; } = "text";
    [JsonPropertyName("obsolete")] public bool Obsolete { get; set; }

    public bool IsPureBool => Kind == "bool" && Values.All(v => v is "yes" or "no");
}

public sealed class ParamInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("required")] public bool Required { get; set; }
    [JsonPropertyName("values")] public List<string> Values { get; set; } = new();
    [JsonPropertyName("flags")] public List<string> Flags { get; set; } = new();
}

public sealed class SectionInfo
{
    [JsonIgnore] public string Name { get; set; } = "";
    [JsonPropertyName("topic")] public string Topic { get; set; } = "";
    [JsonPropertyName("params")] public List<ParamInfo> Params { get; set; } = new();

    public ParamInfo? Param(string name) => Params.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public IReadOnlyList<string> Flags => Param("Flags")?.Flags ?? (IReadOnlyList<string>)Array.Empty<string>();
}

public sealed class MessageInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("default")] public string Default { get; set; } = "";
}

/// <summary>Daten zu Direktiven, Abschnitten, Parametern und Flags von Inno Setup 7 (aus dessen Hilfe erzeugt).</summary>
public sealed class InnoSchema
{
    [JsonPropertyName("setupCategories")] public List<SetupCategory> SetupCategories { get; set; } = new();
    [JsonPropertyName("directives")] public Dictionary<string, DirectiveInfo> Directives { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonPropertyName("langOptions")] public List<string> LangOptions { get; set; } = new();
    [JsonPropertyName("sections")] public Dictionary<string, SectionInfo> Sections { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonPropertyName("messages")] public List<MessageInfo> Messages { get; set; } = new();
    [JsonPropertyName("constants")] public List<string> Constants { get; set; } = new();

    private static readonly Lazy<InnoSchema> _instance = new(Load);
    public static InnoSchema Instance => _instance.Value;

    /// <summary>Abschnitte, die Inno Setup nicht kennt, die die IDE aber verwaltet.</summary>
    public static readonly string[] IdeSections = ["PreCompile", "PostCompile"];

    public static readonly string[] AllSectionNames =
        ["Setup", "LangOptions", "Types", "Components", "Tasks", "Dirs", "Files", "Icons", "INI", "InstallDelete",
         "UninstallDelete", "Languages", "Messages", "CustomMessages", "Registry", "Run", "UninstallRun", "ISSigKeys",
         "Code", "PreCompile", "PostCompile"];

    private static InnoSchema Load()
    {
        using var s = typeof(InnoSchema).Assembly.GetManifestResourceStream("innosetup7.json")
                      ?? throw new InvalidOperationException("Schema resource missing");
        var schema = JsonSerializer.Deserialize<InnoSchema>(s) ?? new InnoSchema();
        schema.Directives = new Dictionary<string, DirectiveInfo>(schema.Directives, StringComparer.OrdinalIgnoreCase);
        schema.Sections = new Dictionary<string, SectionInfo>(schema.Sections, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in schema.Directives) v.Name = k;
        foreach (var (k, v) in schema.Sections) v.Name = k;
        var prePost = new SectionInfo
        {
            Params =
            [
                new ParamInfo { Name = "Name", Required = true },
                new ParamInfo { Name = "Parameters" },
                new ParamInfo { Name = "Flags", Flags = ["abortonerror", "cmdprompt", "redirectoutput"] },
            ]
        };
        schema.Sections["PreCompile"] = new SectionInfo { Name = "PreCompile", Params = prePost.Params };
        schema.Sections["PostCompile"] = new SectionInfo { Name = "PostCompile", Params = prePost.Params };
        return schema;
    }

    public DirectiveInfo? Directive(string name) => Directives.TryGetValue(name, out var d) ? d : null;
    public SectionInfo? Section(string name) => Sections.TryGetValue(name, out var s) ? s : null;
    public string? DefaultMessage(string id) => Messages.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Default;
}

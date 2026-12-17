using System.Text;
using ScriptWorkbench.Core.Compiler;
using ScriptWorkbench.Core.Debugging;
using ScriptWorkbench.Core.Generators;
using ScriptWorkbench.Core.IO;
using ScriptWorkbench.Core.Model;
using ScriptWorkbench.Core.Schema;
using ScriptWorkbench.Core.Validation;

namespace ScriptWorkbench.Tests;

public class RoundTripTests
{
    public static IEnumerable<object[]> ExampleScripts()
    {
        var inst = InnoSetupInstallation.FindAll().FirstOrDefault(i => i.MajorVersion >= 7) ?? InnoSetupInstallation.FindAll().FirstOrDefault();
        if (inst == null || !Directory.Exists(inst.ExamplesDirectory)) yield break;
        foreach (var f in Directory.GetFiles(inst.ExamplesDirectory, "*.iss")) yield return [f];
    }

    [Theory]
    [MemberData(nameof(ExampleScripts))]
    public void Examples_LoadSave_ByteIdentical(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var loaded = ScriptFile.Decode(bytes);
        var model = ScriptModel.Parse(loaded.Text);
        // Modell aus Zeilen wieder zusammensetzen
        var rebuilt = string.Concat(model.Lines.Select(l => l.Text + l.Eol));
        Assert.Equal(loaded.Text, rebuilt);
        // Alle Einträge unverändert serialisieren
        foreach (var l in model.Lines.Where(l => l.Kind == LineKind.Entry))
            Assert.Equal(l.Text, Entry.Parse(l.Text).ToText());
        var saved = ScriptFile.Encode(rebuilt, SaveEncoding.Auto, loaded);
        Assert.Equal(bytes, saved);
    }

    [Fact]
    public void Examples_Found() => Assert.NotEmpty(ExampleScripts());
}

public class ModelTests
{
    const string Script = "[Setup]\r\nAppName=Test\r\nAppVersion=1.0\r\n\r\n[Files]\r\nSource: \"a.exe\"; DestDir: \"{app}\"; Flags: ignoreversion\r\n; Kommentar\r\nSource: \"b.txt\"; DestDir: \"{app}\"\r\n\r\n[Code]\r\nprocedure X;\r\nbegin\r\nend;\r\n";

    [Fact]
    public void Parse_SectionsAndKinds()
    {
        var m = ScriptModel.Parse(Script);
        Assert.Equal(["Setup", "Files", "Code"], m.Sections.Select(s => s.Name));
        Assert.Equal("Test", m.GetDirective("Setup", "appname"));
        Assert.Equal(2, m.Entries("Files").Count());
        Assert.Equal(LineKind.Comment, m.Lines[6].Kind);
        Assert.Equal(LineKind.Code, m.Lines[10].Kind);
    }

    [Fact]
    public void Entry_ParseQuotesAndSet()
    {
        var e = Entry.Parse("Source: \"a \"\"b\"\".exe\"; DestDir: {app}; Flags: ignoreversion recursesubdirs");
        Assert.Equal("a \"b\".exe", e.Get("Source"));
        Assert.Equal("{app}", e.Get("DestDir"));
        Assert.Equal(["ignoreversion", "recursesubdirs"], e.GetList("Flags"));
        e.Set("Flags", "ignoreversion");
        e.Set("DestName", "x;y");
        Assert.Equal("Source: \"a \"\"b\"\".exe\"; DestDir: {app}; Flags: ignoreversion; DestName: \"x;y\"", e.ToText());
    }

    [Fact]
    public void Entry_CheckExpressionWithSemicolonInQuotes()
    {
        var e = Entry.Parse("Filename: \"x\"; Check: Foo('a;b'); Flags: nowait");
        Assert.Equal("Foo('a;b')", e.Get("Check"));
        Assert.Equal("nowait", e.Get("Flags"));
    }

    [Fact]
    public void Edit_SetDirective_ReplaceAddRemove()
    {
        var m = ScriptModel.Parse(Script);
        var ed = new ScriptEdit(m);
        ed.SetDirective("Setup", "AppVersion", "2.0");
        ed.SetDirective("Setup", "AppPublisher", "Ich");
        ed.SetDirective("Setup", "AppName", null);
        var t = ed.Apply();
        Assert.Contains("AppVersion=2.0\r\nAppPublisher=Ich\r\n\r\n[Files]", t);
        Assert.DoesNotContain("AppName", t);
    }

    [Fact]
    public void Edit_CreateSectionAtCanonicalPosition()
    {
        var m = ScriptModel.Parse(Script);
        var ed = new ScriptEdit(m);
        ed.AppendToSection("Icons", ["Name: \"{group}\\A\"; Filename: \"{app}\\a.exe\""]);
        ed.AppendToSection("Languages", ["Name: \"de\"; MessagesFile: \"compiler:Languages\\German.isl\""]);
        var t = ed.Apply();
        var m2 = ScriptModel.Parse(t);
        Assert.Equal(["Setup", "Languages", "Files", "Icons", "Code"], m2.Sections.Select(s => s.Name));
    }

    [Fact]
    public void Edit_MoveAndDelete()
    {
        var m = ScriptModel.Parse(Script);
        var ed = new ScriptEdit(m);
        var lines = m.Entries("Files").Select(x => x.Line).ToList();
        ed.ReplaceLine(lines[0].Index, lines[1].Text);
        ed.ReplaceLine(lines[1].Index, lines[0].Text);
        var t = ed.Apply();
        var files = ScriptModel.Parse(t).Entries("Files").Select(x => x.Entry.Get("Source")).ToList();
        Assert.Equal(["b.txt", "a.exe"], files);

        var ed2 = new ScriptEdit(m);
        ed2.DeleteLine(lines[0].Index);
        ed2.InsertLinesBefore(lines[1].Index + 1, [lines[0].Text]);
        files = ScriptModel.Parse(ed2.Apply()).Entries("Files").Select(x => x.Entry.Get("Source")).ToList();
        Assert.Equal(["b.txt", "a.exe"], files);
    }

    [Fact]
    public void Edit_AppendToEmptyText()
    {
        var ed = new ScriptEdit(ScriptModel.Parse(""));
        ed.SetDirective("Setup", "AppName", "X");
        Assert.Equal("[Setup]\r\nAppName=X\r\n", ed.Apply());
    }

    [Fact]
    public void Encoding_AnsiAndUtf8()
    {
        var ansi = ScriptFile.Encode("Größe", SaveEncoding.Auto, null);
        Assert.Equal(5, ansi.Length);
        var utf = ScriptFile.Encode("Ω", SaveEncoding.Auto, null);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF, 0xCE, 0xA9 }, utf);
        Assert.Equal("Größe", ScriptFile.Decode(ansi).Text);
    }
}

public class SchemaAndValidationTests
{
    [Fact]
    public void Schema_Loaded()
    {
        var s = InnoSchema.Instance;
        Assert.True(s.Directives.Count > 150);
        Assert.Contains("ignoreversion", s.Section("Files")!.Flags);
        Assert.True(s.Directive("AppName")!.Required);
        Assert.Contains("lzma2/max", s.Directive("Compression")!.Values);
        Assert.NotNull(s.DefaultMessage("SetupAppTitle"));
    }

    [Fact]
    public void Validator_FindsProblems()
    {
        var m = ScriptModel.Parse("[Setup]\nAppNmae=X\n[Files]\nSource: \"a\"; Flags: foo\nDestDir: \"{app}\"; Bla: 1\n");
        var d = ScriptValidator.Validate(m);
        Assert.Contains(d, x => x.Message.Contains("AppNmae"));
        Assert.Contains(d, x => x.Message.Contains("foo"));
        Assert.Contains(d, x => x.Message.Contains("Bla"));
        Assert.Contains(d, x => x.Message.Contains("DestDir"));
    }
}

public class GeneratorTests
{
    [Fact]
    public void Wizard_ProducesValidScript()
    {
        var d = new WizardData { AppName = "Demo", AppVersion = "1.2", AppPublisher = "Firma", AppUrl = "https://example.org", MainExe = @"C:\x\demo.exe", InternetShortcut = true, UninstallIcon = true };
        var text = WizardScriptGenerator.Generate(d);
        var m = ScriptModel.Parse(text);
        Assert.Equal(["Setup", "Languages", "Tasks", "Files", "Icons", "Run"], m.Sections.Select(s => s.Name));
        var diags = ScriptValidator.Validate(m).Where(x => x.Severity == DiagnosticSeverity.Error).ToList();
        Assert.Empty(diags);
    }

    [Fact]
    public void RegImport()
    {
        var reg = "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\Software\\Test]\r\n\"Name\"=\"Wert\"\r\n\"Zahl\"=dword:0000000a\r\n@=\"Std\"\r\n";
        var lines = Importers.FromRegFile(reg);
        Assert.Equal(4, lines.Count);
        Assert.Equal("Root: HKCU; Subkey: \"Software\\Test\"; ValueType: dword; ValueName: \"Zahl\"; ValueData: \"$A\"; Flags: uninsdeletevalue", lines[2]);
        Assert.Contains("ValueName: \"\"", lines[3]);
    }

    [Fact]
    public void IniImport()
    {
        var lines = Importers.FromIni("[Main]\nA=1\nB = zwei\n", "{app}\\x.ini");
        Assert.Equal("Filename: \"{app}\\x.ini\"; Section: \"Main\"; Key: \"A\"; String: \"1\"", lines[0]);
    }

    [Fact]
    public void IsccJsonParsing()
    {
        var m = IsccCompiler.ParseJsonLine("{\"line\":7,\"filename\":\"C:\\\\x.iss\",\"message\":\"Fehler\",\"severity\":\"error\"}");
        Assert.Equal(MessageLevel.Error, m.Level);
        Assert.Equal(7, m.Line);
        var w = IsccCompiler.ParseJsonLine("{\"message\":\"   Line 11: Warning: X\",\"severity\":\"warning\"}");
        Assert.Equal(11, w.Line);
    }
}

public class CompilerIntegrationTests
{
    private static InnoSetupInstallation? Inst => InnoSetupInstallation.FindAll().FirstOrDefault(i => i.MajorVersion >= 7);

    private static string TempScript(string body)
    {
        var dir = Path.Combine(Path.GetTempPath(), "swtest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var p = Path.Combine(dir, "t.iss");
        File.WriteAllText(p, body, Encoding.UTF8);
        return p;
    }

    [Fact]
    public void DllCompile_ProducesDebugInfo()
    {
        if (Inst == null) return;
        var p = TempScript("[Setup]\r\nAppName=T\r\nAppVersion=1\r\nDefaultDirName={autopf}\\T\r\nOutputDir=out\r\n[Code]\r\nfunction InitializeSetup: Boolean;\r\nbegin\r\n  Result := True;\r\nend;\r\n");
        using var c = new DllCompiler(Inst);
        Assert.True(c.BinVersion >= 0x07000000);
        var r = c.Compile(new CompileOptions { ScriptPath = p });
        Assert.True(r.Success, r.ErrorMessage);
        Assert.NotNull(r.DebugInfo);
        var info = DebugInfo.Parse(r.DebugInfo!);
        Assert.Contains(info.Entries, e => e.Kind == DebugEntryKind.CodeLine);
        Assert.True(File.Exists(r.OutputExe));
    }

    [Fact]
    public void DllCompile_ReportsError()
    {
        if (Inst == null) return;
        var p = TempScript("[Setup]\r\nAppName=T\r\nAppVersion=1\r\nDefaultDirName={autopf}\\T\r\n[Files]\r\nSource: \"x\"; DestDir: \"{app}\"; Flags: quatsch\r\n");
        using var c = new DllCompiler(Inst);
        var r = c.Compile(new CompileOptions { ScriptPath = p, OutputDisabled = true });
        Assert.False(r.Success);
        Assert.Equal(6, r.ErrorLine);
    }
}

public class RobustnessTests
{
    [Fact(Timeout = 5000)]
    public async Task TextBeforeFirstSection_DoesNotHang()
    {
        await Task.Run(() =>
        {
            var m = ScriptWorkbench.Core.Model.ScriptModel.Parse("x\n[Setup]\nAppName=\n");
            Assert.NotNull(m);
            var steps = ScriptWorkbench.Core.Compiler.PrePostCompile.ReadSteps(m, "PreCompile");
            Assert.Empty(steps);
        });
    }
}

/// <summary>Zusätzliche Skripte aus der Umgebungsvariable SW_EXTRA_ISS (durch ; getrennt) byte-genau durchreichen.</summary>
public class ExtraScriptTests
{
    [Fact]
    public void ExtraScripts_RoundTripAndEdit()
    {
        var list = Environment.GetEnvironmentVariable("SW_EXTRA_ISS");
        if (string.IsNullOrWhiteSpace(list)) return;
        foreach (var path in list.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var bytes = File.ReadAllBytes(path);
            var loaded = ScriptWorkbench.Core.IO.ScriptFile.Decode(bytes);
            var model = ScriptWorkbench.Core.Model.ScriptModel.Parse(loaded.Text);
            Assert.Equal(loaded.Text, string.Concat(model.Lines.Select(l => l.Text + l.Eol)));
            var again = ScriptWorkbench.Core.IO.ScriptFile.Encode(loaded.Text, ScriptWorkbench.Core.IO.SaveEncoding.Auto, loaded);
            Assert.True(bytes.SequenceEqual(again), $"{path}: Bytes weichen nach dem Speichern ab");
            var diags = ScriptWorkbench.Core.Validation.ScriptValidator.Validate(model);
            foreach (var d in diags) Console.WriteLine($"{Path.GetFileName(path)} Z{d.Line + 1}: {d.Severity} {d.Message}");
        }
    }
}

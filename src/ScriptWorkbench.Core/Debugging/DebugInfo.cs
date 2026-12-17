using System.Buffers.Binary;

namespace ScriptWorkbench.Core.Debugging;

public enum DebugEntryKind { Dir, File, Icon, Ini, Registry, InstallDelete, UninstallDelete, Run, UninstallRun, CodeLine }

/// <summary>Zuordnung eines Abschnittseintrags bzw. einer [Code]-Zeile zu Datei und Zeile (Zeile 0-basiert).</summary>
public readonly record struct DebugEntry(int FileIndex, int Line, DebugEntryKind Kind, int Index, bool StepOutMarker);

public readonly record struct VariableDebugEntry(int FileIndex, int Line1, int Col1, byte[] Raw);

/// <summary>Debug-Informationen des Compilers (Format "isxd", Version 5).</summary>
public sealed class DebugInfo
{
    public const uint HeaderId = 0x64787369;
    public const int HeaderVersion = 5;

    public List<DebugEntry> Entries { get; } = new();
    public List<VariableDebugEntry> Variables { get; } = new();
    public byte[] CompiledCodeText { get; private set; } = [];
    public byte[] CompiledCodeDebugInfo { get; private set; } = [];

    public static DebugInfo Parse(byte[] data)
    {
        var span = data.AsSpan();
        if (span.Length < 24 || BinaryPrimitives.ReadUInt32LittleEndian(span) != HeaderId)
            throw new InvalidDataException(L("Unbekanntes Format der Debug-Informationen"));
        int version = BinaryPrimitives.ReadInt32LittleEndian(span[4..]);
        if (version != HeaderVersion)
            throw new InvalidDataException(LF("Debug-Informationen Version {0} wird nicht unterstützt (erwartet {1})", version, HeaderVersion));
        int entryCount = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
        int varCount = BinaryPrimitives.ReadInt32LittleEndian(span[12..]);
        int codeLen = BinaryPrimitives.ReadInt32LittleEndian(span[16..]);
        int codeDbgLen = BinaryPrimitives.ReadInt32LittleEndian(span[20..]);
        var info = new DebugInfo();
        int p = 24;
        for (int i = 0; i < entryCount; i++, p += 17)
        {
            var e = span.Slice(p, 17);
            info.Entries.Add(new DebugEntry(
                BinaryPrimitives.ReadInt32LittleEndian(e),
                BinaryPrimitives.ReadInt32LittleEndian(e[4..]) - 1,
                (DebugEntryKind)BinaryPrimitives.ReadInt32LittleEndian(e[8..]),
                BinaryPrimitives.ReadInt32LittleEndian(e[12..]),
                e[16] != 0));
        }
        for (int i = 0; i < varCount; i++, p += 152)
        {
            var raw = span.Slice(p, 152).ToArray();
            info.Variables.Add(new VariableDebugEntry(
                BinaryPrimitives.ReadInt32LittleEndian(raw), BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(4)),
                BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(8)), raw));
        }
        info.CompiledCodeText = span.Slice(p, codeLen).ToArray(); p += codeLen;
        info.CompiledCodeDebugInfo = span.Slice(p, codeDbgLen).ToArray();
        return info;
    }

    public DebugEntry? Find(int kind, int index)
    {
        foreach (var e in Entries) if ((int)e.Kind == kind && e.Index == index) return e;
        return null;
    }

    /// <summary>Erster Eintrag auf einer Zeile (für "Ausführen bis Cursor").</summary>
    public DebugEntry? FirstOnLine(int fileIndex, int line)
    {
        foreach (var e in Entries) if (e.FileIndex == fileIndex && e.Line == line) return e;
        return null;
    }

    public bool HasCode(int fileIndex, int line) => FirstOnLine(fileIndex, line) != null;
}

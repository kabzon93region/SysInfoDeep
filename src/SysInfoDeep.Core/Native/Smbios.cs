using System.Text;

namespace SysInfoDeep.Core.Native;

/// <summary>A parsed SMBIOS structure with its formatted area and string table.</summary>
public sealed class SmbiosStructure
{
    private readonly IReadOnlyList<string> _strings;

    public SmbiosStructure(byte type, byte[] formatted, IReadOnlyList<string> strings)
    {
        Type = type;
        Formatted = formatted;
        _strings = strings;
    }

    public byte Type { get; }

    /// <summary>Structure body without the 4-byte header (type, length, handle).</summary>
    public byte[] Formatted { get; }

    public IReadOnlyList<string> Strings => _strings;

    /// <summary>Reads a string reference field (1-based index into the string table).</summary>
    public string GetString(int offset)
    {
        if (offset < 0 || offset >= Formatted.Length)
        {
            return string.Empty;
        }

        int index = Formatted[offset];
        if (index == 0 || index > _strings.Count)
        {
            return string.Empty;
        }

        return _strings[index - 1];
    }

    public ushort GetWord(int offset) => offset >= 0 && offset + 1 < Formatted.Length
        ? BitConverter.ToUInt16(Formatted, offset)
        : (ushort)0;

    public uint GetDword(int offset) => offset >= 0 && offset + 3 < Formatted.Length
        ? BitConverter.ToUInt32(Formatted, offset)
        : 0;

    public byte GetByte(int offset) => offset >= 0 && offset < Formatted.Length ? Formatted[offset] : (byte)0;
}

/// <summary>
/// Raw SMBIOS table reader. SMBIOS is a low-trust source (firmware can lie), so the value
/// here is the comparison with CPUID/memory APIs, not the value itself (FR-004, FR-007).
/// </summary>
public static class SmbiosReader
{
    public static bool TryRead(out IReadOnlyList<SmbiosStructure> structures, out string error)
    {
        structures = Array.Empty<SmbiosStructure>();
        error = string.Empty;

        try
        {
            uint size = Win32Native.GetSystemFirmwareTable(Win32Native.SmbiosProviderSignature, 0, null, 0);
            if (size == 0)
            {
                error = "SMBIOS недоступен (нет таблицы прошивки или нет прав администратора).";
                return false;
            }

            var buffer = new byte[size];
            uint written = Win32Native.GetSystemFirmwareTable(Win32Native.SmbiosProviderSignature, 0, buffer, size);
            if (written == 0)
            {
                error = "SMBIOS не прочитан: прошивка не отдала таблицу.";
                return false;
            }

            if (written < 8)
            {
                error = "SMBIOS не прочитан: таблица короче заголовка.";
                return false;
            }

            // RawSMBIOSData: BYTE Used20CallingMethod, 3 bytes reserved, BYTE MajorVersion,
            // BYTE MinorVersion, BYTE DmiRevision, DWORD Length, then the structure table.
            int tableLength = BitConverter.ToInt32(buffer, 4);
            if (tableLength <= 0 || tableLength > buffer.Length - 8)
            {
                tableLength = buffer.Length - 8;
            }

            structures = Parse(buffer, 8, tableLength);
            return true;
        }
        catch (Exception ex)
        {
            error = "SMBIOS не прочитан: " + ex.Message;
            return false;
        }
    }

    /// <summary>Parses the structure table: each structure ends with a double NUL string terminator.</summary>
    public static IReadOnlyList<SmbiosStructure> Parse(byte[] buffer, int offset, int length)
    {
        var result = new List<SmbiosStructure>();
        int end = Math.Min(buffer.Length, offset + length);
        int position = offset;

        while (position + 4 <= end)
        {
            byte type = buffer[position];
            byte formattedLength = buffer[position + 1];

            if (type == 0x7F && formattedLength == 0)
            {
                break; // end-of-table marker
            }

            if (formattedLength < 4 || position + formattedLength > end)
            {
                break;
            }

            var formatted = new byte[formattedLength - 4];
            Array.Copy(buffer, position + 4, formatted, 0, formatted.Length);

            int cursor = position + formattedLength;
            var strings = new List<string>();
            int stringStart = cursor;

            while (cursor + 1 < end)
            {
                if (buffer[cursor] == 0 && buffer[cursor + 1] == 0)
                {
                    cursor += 2;
                    break;
                }

                if (buffer[cursor] == 0)
                {
                    strings.Add(Encoding.ASCII.GetString(buffer, stringStart, cursor - stringStart));
                    cursor++;
                    stringStart = cursor;
                    continue;
                }

                cursor++;
            }

            result.Add(new SmbiosStructure(type, formatted, strings));
            position = cursor;
        }

        return result;
    }

    public static SmbiosStructure? First(IReadOnlyList<SmbiosStructure> structures, byte type) =>
        structures.FirstOrDefault(s => s.Type == type);
}

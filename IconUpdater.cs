using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LauncherIcon;

internal static class IconUpdater
{
    private const uint LOAD_LIBRARY_AS_DATAFILE = 0x00000002;
    private const uint LOAD_LIBRARY_AS_IMAGE_RESOURCE = 0x00000020;
    private const int RT_ICON = 3;
    private const int RT_GROUP_ICON = 14;
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    private delegate bool EnumResNameProc(IntPtr hModule, IntPtr lpszType, IntPtr lpszName, IntPtr lParam);
    private delegate bool EnumResLangProc(IntPtr hModule, IntPtr lpszType, IntPtr lpszName, ushort wIDLanguage, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string lpLibFileName, IntPtr hFile, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr hLibModule);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumResourceNamesW(IntPtr hModule, IntPtr lpszType, EnumResNameProc lpEnumFunc, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumResourceLanguagesW(IntPtr hModule, IntPtr lpszType, IntPtr lpName, EnumResLangProc lpEnumFunc, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr BeginUpdateResourceW(string pFileName, [MarshalAs(UnmanagedType.Bool)] bool bDeleteExistingResources);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool UpdateResourceW(
        IntPtr hUpdate,
        IntPtr lpType,
        IntPtr lpName,
        ushort wLanguage,
        byte[]? lpData,
        uint cbData);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EndUpdateResourceW(IntPtr hUpdate, [MarshalAs(UnmanagedType.Bool)] bool fDiscard);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindResourceExW(IntPtr hModule, IntPtr lpType, IntPtr lpName, ushort wLanguage);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LoadResource(IntPtr hModule, IntPtr hResInfo);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr hResData);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SizeofResource(IntPtr hModule, IntPtr hResInfo);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    private sealed record ResourceEntry(object NameOrId, List<ushort> Languages);

    private sealed record IconImageEntry(
        byte Width,
        byte Height,
        byte ColorCount,
        byte Reserved,
        ushort Planes,
        ushort BitCount,
        byte[] ImageBytes);

    /// <summary>
    /// Loads the embedded default GTA-VI.ico bytes from the assembly resources.
    /// </summary>
    public static byte[] LoadEmbeddedDefaultIconBytes()
    {
        var assembly = Assembly.GetExecutingAssembly();
        const string resourceName = "LauncherIcon.Assets.GTA-VI.ico";
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' was not found.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Replaces the main icon of the target PE executable with the provided .ico bytes.
    /// </summary>
    public static void ReplaceExeIcon(string exePath, byte[] icoBytes, bool createBackup)
    {
        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException("El archivo .exe no existe.", exePath);
        }

        List<IconImageEntry> iconEntries = ParseIco(icoBytes);

        if (createBackup)
        {
            string backupPath = exePath + ".bak";
            if (!File.Exists(backupPath))
            {
                File.Copy(exePath, backupPath, overwrite: false);
            }
            else
            {
                string timestampedBackup = $"{exePath}.{DateTime.Now:yyyyMMdd_HHmmss}.bak";
                File.Copy(exePath, timestampedBackup, overwrite: true);
            }
        }

        var existingGroups = InspectResources(exePath, RT_GROUP_ICON);
        var existingIcons = InspectResources(exePath, RT_ICON);

        IntPtr hUpdate = BeginUpdateResourceW(exePath, bDeleteExistingResources: false);
        if (hUpdate == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo abrir el .exe para modificar sus recursos.");
        }

        bool discard = true;
        try
        {
            // Remove existing RT_ICON and RT_GROUP_ICON entries so no stale icons remain.
            DeleteResources(hUpdate, RT_ICON, existingIcons);
            DeleteResources(hUpdate, RT_GROUP_ICON, existingGroups);

            // Write each icon image as RT_ICON with sequential IDs starting at 1.
            for (int i = 0; i < iconEntries.Count; i++)
            {
                byte[] img = iconEntries[i].ImageBytes;
                IntPtr iconId = new IntPtr(i + 1);
                if (!UpdateResourceW(hUpdate, new IntPtr(RT_ICON), iconId, 0, img, (uint)img.Length))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Error al escribir RT_ICON #{i + 1}.");
                }
            }

            // Preserve the original primary group name/ID if one existed; otherwise use ID 1.
            object targetGroupName = existingGroups.Count > 0 ? existingGroups[0].NameOrId : 1;
            byte[] groupData = BuildGroupIconDir(iconEntries);

            if (!UpdateResourceWithNameOrId(hUpdate, RT_GROUP_ICON, targetGroupName, 0, groupData))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Error al escribir RT_GROUP_ICON.");
            }

            discard = false;
        }
        finally
        {
            if (!EndUpdateResourceW(hUpdate, discard) && !discard)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Error al guardar los cambios en el archivo .exe.");
            }
        }

        SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
    }

    private static List<IconImageEntry> ParseIco(byte[] icoBytes)
    {
        if (icoBytes.Length < 22)
        {
            throw new InvalidDataException("El archivo .ico es demasiado pequeño o está dañado.");
        }

        using var ms = new MemoryStream(icoBytes);
        using var br = new BinaryReader(ms);

        ushort reserved = br.ReadUInt16();
        ushort type = br.ReadUInt16();
        ushort count = br.ReadUInt16();

        if (reserved != 0 || type != 1 || count == 0)
        {
            throw new InvalidDataException("El archivo seleccionado no tiene una cabecera .ico válida.");
        }

        if (icoBytes.Length < 6 + count * 16)
        {
            throw new InvalidDataException("El directorio del archivo .ico está incompleto.");
        }

        var entries = new List<IconImageEntry>(count);
        for (int i = 0; i < count; i++)
        {
            byte width = br.ReadByte();
            byte height = br.ReadByte();
            byte colorCount = br.ReadByte();
            byte entryReserved = br.ReadByte();
            ushort planes = br.ReadUInt16();
            ushort bitCount = br.ReadUInt16();
            uint bytesInRes = br.ReadUInt32();
            uint imageOffset = br.ReadUInt32();

            if (imageOffset + bytesInRes > icoBytes.Length || bytesInRes == 0)
            {
                throw new InvalidDataException($"La entrada #{i} del .ico apunta fuera del archivo.");
            }

            byte[] imageBytes = new byte[bytesInRes];
            Buffer.BlockCopy(icoBytes, (int)imageOffset, imageBytes, 0, (int)bytesInRes);

            entries.Add(new IconImageEntry(width, height, colorCount, entryReserved, planes, bitCount, imageBytes));
        }

        return entries;
    }

    private static byte[] BuildGroupIconDir(List<IconImageEntry> entries)
    {
        using var ms = new MemoryStream(6 + entries.Count * 14);
        using var bw = new BinaryWriter(ms);

        bw.Write((ushort)0); // Reserved
        bw.Write((ushort)1); // Type = 1 (ICON)
        bw.Write((ushort)entries.Count);

        for (int i = 0; i < entries.Count; i++)
        {
            IconImageEntry e = entries[i];
            bw.Write(e.Width);
            bw.Write(e.Height);
            bw.Write(e.ColorCount);
            bw.Write(e.Reserved);
            bw.Write(e.Planes == 0 ? (ushort)1 : e.Planes);
            bw.Write(e.BitCount == 0 ? (ushort)32 : e.BitCount);
            bw.Write((uint)e.ImageBytes.Length);
            bw.Write((ushort)(i + 1)); // nID matching RT_ICON ID
        }

        return ms.ToArray();
    }

    private static List<ResourceEntry> InspectResources(string exePath, int resourceType)
    {
        var result = new List<ResourceEntry>();
        IntPtr hModule = LoadLibraryExW(exePath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
        if (hModule == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo cargar el archivo .exe. Verifica que sea un ejecutable válido.");
        }

        try
        {
            EnumResourceNamesW(hModule, new IntPtr(resourceType), (mod, type, name, lParam) =>
            {
                object nameOrId = IsIntResource(name)
                    ? name.ToInt32()
                    : Marshal.PtrToStringUni(name) ?? string.Empty;

                var langs = new List<ushort>();
                EnumResourceLanguagesW(mod, type, name, (m, t, n, lang, lp) =>
                {
                    langs.Add(lang);
                    return true;
                }, IntPtr.Zero);

                if (langs.Count == 0)
                {
                    langs.Add(0);
                }

                result.Add(new ResourceEntry(nameOrId, langs));
                return true;
            }, IntPtr.Zero);
        }
        finally
        {
            FreeLibrary(hModule);
        }

        return result;
    }

    private static void DeleteResources(IntPtr hUpdate, int resourceType, List<ResourceEntry> entries)
    {
        foreach (ResourceEntry entry in entries)
        {
            foreach (ushort lang in entry.Languages)
            {
                UpdateResourceWithNameOrId(hUpdate, resourceType, entry.NameOrId, lang, null);
            }
        }
    }

    private static bool UpdateResourceWithNameOrId(IntPtr hUpdate, int resourceType, object nameOrId, ushort lang, byte[]? data)
    {
        IntPtr typePtr = new IntPtr(resourceType);
        uint size = data is null ? 0u : (uint)data.Length;

        if (nameOrId is int id)
        {
            return UpdateResourceW(hUpdate, typePtr, new IntPtr(id), lang, data, size);
        }

        IntPtr strPtr = Marshal.StringToHGlobalUni((string)nameOrId);
        try
        {
            return UpdateResourceW(hUpdate, typePtr, strPtr, lang, data, size);
        }
        finally
        {
            Marshal.FreeHGlobal(strPtr);
        }
    }

    /// <summary>
    /// Checks whether the target .exe already has the exact same icon resources applied.
    /// </summary>
    public static bool HasIconAlreadyApplied(string exePath, byte[] icoBytes)
    {
        if (!File.Exists(exePath))
        {
            return false;
        }

        try
        {
            List<IconImageEntry> expectedEntries = ParseIco(icoBytes);
            byte[] expectedGroup = BuildGroupIconDir(expectedEntries);

            List<ResourceEntry> existingGroups = InspectResources(exePath, RT_GROUP_ICON);
            if (existingGroups.Count != 1)
            {
                return false;
            }

            IntPtr hModule = LoadLibraryExW(exePath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
            if (hModule == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                ResourceEntry groupEntry = existingGroups[0];
                ushort groupLang = groupEntry.Languages.Count > 0 ? groupEntry.Languages[0] : (ushort)0;
                byte[]? actualGroup = ReadResourceBytes(hModule, RT_GROUP_ICON, groupEntry.NameOrId, groupLang);
                if (actualGroup is null || !actualGroup.AsSpan().SequenceEqual(expectedGroup))
                {
                    return false;
                }

                for (int i = 0; i < expectedEntries.Count; i++)
                {
                    byte[]? actualIcon = ReadResourceBytes(hModule, RT_ICON, i + 1, 0);
                    if (actualIcon is null || !actualIcon.AsSpan().SequenceEqual(expectedEntries[i].ImageBytes))
                    {
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                FreeLibrary(hModule);
            }
        }
        catch
        {
            return false;
        }
    }

    private static byte[]? ReadResourceBytes(IntPtr hModule, int resourceType, object nameOrId, ushort lang)
    {
        IntPtr typePtr = new IntPtr(resourceType);
        IntPtr hResInfo;

        if (nameOrId is int id)
        {
            hResInfo = FindResourceExW(hModule, typePtr, new IntPtr(id), lang);
        }
        else
        {
            IntPtr strPtr = Marshal.StringToHGlobalUni((string)nameOrId);
            try
            {
                hResInfo = FindResourceExW(hModule, typePtr, strPtr, lang);
            }
            finally
            {
                Marshal.FreeHGlobal(strPtr);
            }
        }

        if (hResInfo == IntPtr.Zero)
        {
            return null;
        }

        uint size = SizeofResource(hModule, hResInfo);
        if (size == 0)
        {
            return null;
        }

        IntPtr hResData = LoadResource(hModule, hResInfo);
        if (hResData == IntPtr.Zero)
        {
            return null;
        }

        IntPtr pData = LockResource(hResData);
        if (pData == IntPtr.Zero)
        {
            return null;
        }

        byte[] buffer = new byte[size];
        Marshal.Copy(pData, buffer, 0, (int)size);
        return buffer;
    }

    private static bool IsIntResource(IntPtr value)
    {
        return ((ulong)value.ToInt64() >> 16) == 0;
    }
}

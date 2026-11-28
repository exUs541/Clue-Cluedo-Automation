using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using Il2CppInterop.Runtime.Injection;

namespace ClueTempoMod;

// Il2CppInterop (part of BepInEx) finds internal engine functions by searching the machine
// code. With this game's Unity version the search for "Class::GetDefaultFieldValue" ends up
// in an unrelated function. The hook then drops some of that function's arguments, and the
// game crashes when a token moves. This mod does not need the hook, so it restores the
// original bytes of the hooked function from GameAssembly.dll.
// See https://github.com/BepInEx/Il2CppInterop/pull/291
internal static class HookRepair
{
    private const string HelperType = "Il2CppInterop.Runtime.Injection.InjectorHelpers";
    private const string FaultyHook = "GetFieldDefaultValueHook";
    private const int RestoreLength = 32;
    private const uint ExecuteReadWrite = 0x40;

    internal static void Run()
    {
        var helpers = typeof(ClassInjector).Assembly.GetType(HelperType, true);
        var module = GetModuleHandle("GameAssembly.dll");
        if (module == IntPtr.Zero) throw new InvalidOperationException("GameAssembly.dll is not loaded");

        foreach (var field in helpers.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (!field.FieldType.Name.EndsWith("_Hook", StringComparison.Ordinal)) continue;

            var target = HookTarget(field.GetValue(null));
            if (target == IntPtr.Zero) continue;

            var offset = target.ToInt64() - module.ToInt64();
            Plugin.Logger.LogInfo($"{field.Name} sits at GameAssembly+0x{offset:x}");
            if (field.Name == FaultyHook) Restore(target, offset);
        }
    }

    // The address a hook was applied to, or zero if it was never applied.
    private static IntPtr HookTarget(object hook)
    {
        for (var type = hook?.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField("_method",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null) continue;
            return field.GetValue(hook) is Delegate method
                ? Marshal.GetFunctionPointerForDelegate(method)
                : IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    private static void Restore(IntPtr target, long offset)
    {
        var original = ReadFromFile(Path.Combine(Paths.GameRootPath, "GameAssembly.dll"), offset);
        if (original == null) throw new InvalidOperationException("Hooked function not found in the file");

        var current = new byte[RestoreLength];
        Marshal.Copy(target, current, 0, RestoreLength);
        if (current.AsSpan().SequenceEqual(original))
        {
            Plugin.Logger.LogInfo("Faulty hook is not active, nothing to restore");
            return;
        }

        var size = (UIntPtr)RestoreLength;
        if (!VirtualProtect(target, size, ExecuteReadWrite, out var previous))
            throw new InvalidOperationException("Could not unlock the game code in memory");
        Marshal.Copy(original, 0, target, RestoreLength);
        VirtualProtect(target, size, previous, out _);
        FlushInstructionCache(GetCurrentProcess(), target, size);
        Plugin.Logger.LogInfo("Removed the faulty hook (crash fix)");
    }

    // Reads the bytes at a relative virtual address from a Windows program file.
    private static byte[] ReadFromFile(string path, long address)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        var stream = reader.BaseStream;

        stream.Position = 0x3C;
        var header = reader.ReadInt32();
        stream.Position = header + 6;
        var sections = reader.ReadUInt16();
        stream.Position = header + 20;
        var table = header + 24 + reader.ReadUInt16();

        for (var i = 0; i < sections; i++)
        {
            stream.Position = table + 40 * i + 12;
            long start = reader.ReadUInt32();
            long length = reader.ReadUInt32();
            long position = reader.ReadUInt32();
            if (address < start || address + RestoreLength > start + length) continue;

            stream.Position = position + (address - start);
            return reader.ReadBytes(RestoreLength);
        }
        return null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);

    [DllImport("kernel32.dll")]
    private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protection, out uint previous);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);
}

using System.Runtime.InteropServices;

namespace MusicSoftware.Platform.Mac.Native;

/// <summary>macOS の CoreMIDI・CoreFoundation を呼ぶための最小限の宣言。</summary>
internal static unsafe partial class CoreMidi
{
    private const string CoreMidiLib = "/System/Library/Frameworks/CoreMIDI.framework/CoreMIDI";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8Encoding = 0x08000100;

    [LibraryImport(CoreMidiLib)]
    internal static partial int MIDIClientCreate(IntPtr name, IntPtr notifyProc, IntPtr notifyRefCon, out uint client);

    [LibraryImport(CoreMidiLib)]
    internal static partial int MIDIClientDispose(uint client);

    [LibraryImport(CoreMidiLib)]
    internal static partial int MIDIInputPortCreate(
        uint client, IntPtr portName, delegate* unmanaged<IntPtr, IntPtr, IntPtr, void> readProc, IntPtr refCon, out uint port);

    [LibraryImport(CoreMidiLib)]
    internal static partial int MIDIPortDispose(uint port);

    [LibraryImport(CoreMidiLib)]
    internal static partial int MIDIPortConnectSource(uint port, uint source, IntPtr connRefCon);

    [LibraryImport(CoreMidiLib)]
    internal static partial nuint MIDIGetNumberOfSources();

    [LibraryImport(CoreMidiLib)]
    internal static partial uint MIDIGetSource(nuint index);

    [LibraryImport(CoreMidiLib)]
    internal static partial int MIDIObjectGetStringProperty(uint obj, IntPtr propertyId, out IntPtr value);

    [LibraryImport(CoreFoundationLib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr CFStringCreateWithCString(IntPtr allocator, string value, uint encoding);

    [LibraryImport(CoreFoundationLib)]
    internal static partial nint CFStringGetLength(IntPtr value);

    [LibraryImport(CoreFoundationLib)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool CFStringGetCString(IntPtr value, byte* buffer, nint bufferSize, uint encoding);

    [LibraryImport(CoreFoundationLib)]
    internal static partial void CFRelease(IntPtr value);

    /// <summary>CFString を作る（使い終わったら CFRelease）。</summary>
    internal static IntPtr CreateString(string value) => CFStringCreateWithCString(IntPtr.Zero, value, Utf8Encoding);

    /// <summary>CFString を C# の文字列にする。</summary>
    internal static string ToManagedString(IntPtr value)
    {
        nint size = (CFStringGetLength(value) * 4) + 1;
        byte[] buffer = new byte[size];
        fixed (byte* p = buffer)
        {
            return CFStringGetCString(value, p, size, Utf8Encoding)
                ? Marshal.PtrToStringUTF8((IntPtr)p) ?? string.Empty
                : string.Empty;
        }
    }

    /// <summary>入力元（MIDI キーボードなど）の表示名。読めなければ null。</summary>
    internal static string? GetDisplayName(uint endpoint)
    {
        IntPtr library = NativeLibrary.Load(CoreMidiLib);
        IntPtr property = Marshal.ReadIntPtr(NativeLibrary.GetExport(library, "kMIDIPropertyDisplayName"));
        if (MIDIObjectGetStringProperty(endpoint, property, out IntPtr name) != 0 || name == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return ToManagedString(name);
        }
        finally
        {
            CFRelease(name);
        }
    }
}

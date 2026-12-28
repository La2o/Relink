using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Relink.Desktop;

/// <summary>Receives the items chosen with “What depends on this?” in Finder. Info.plist declares the menu entry.</summary>
[SupportedOSPlatform("macos")]
static unsafe partial class FinderMenu
{
    const string ObjC = "/usr/lib/libobjc.A.dylib", AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    static Action<string[]>? open;

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint parent, string name, nuint extra);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint type, nint selector, void* method, string signature);
    [LibraryImport(ObjC)]
    private static partial void objc_registerClassPair(nint type);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector, nint value);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector, nint first, nint second);
    [LibraryImport(AppKit)]
    private static partial void NSUpdateDynamicServices();

    public static void Register(Action<string[]> receive)
    {
        open = receive;
        nint type = objc_allocateClassPair(objc_getClass("NSObject"), "RelinkFinderMenu", 0);
        delegate* unmanaged<nint, nint, nint, nint, nint, void> inspect = &Inspect;
        class_addMethod(type, sel_registerName("inspect:userData:error:"), inspect, "v@:@@^@");
        objc_registerClassPair(type);
        // macOS keeps no reference of its own, so this one lives as long as the app.
        nint provider = Send(type, sel_registerName("new"));
        Send(Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication")),
            sel_registerName("setServicesProvider:"), provider);
        NSUpdateDynamicServices();
    }

    [UnmanagedCallersOnly]
    static void Inspect(nint self, nint selector, nint pasteboard, nint userData, nint error)
    {
        // An exception must not cross back into AppKit.
        try
        {
            nint classes = Send(objc_getClass("NSArray"), sel_registerName("arrayWithObject:"), objc_getClass("NSURL"));
            nint urls = Send(pasteboard, sel_registerName("readObjectsForClasses:options:"), classes, 0);
            var paths = new List<string>();
            for (nint i = 0, count = urls == 0 ? 0 : Send(urls, sel_registerName("count")); i < count; i++)
            {
                nint url = Send(urls, sel_registerName("objectAtIndex:"), i);
                nint path = Send(url, sel_registerName("path"));
                if ((byte)Send(url, sel_registerName("isFileURL")) != 0 && path != 0 &&
                    Marshal.PtrToStringUTF8(Send(path, sel_registerName("UTF8String"))) is { Length: > 0 } text) paths.Add(text);
            }
            open?.Invoke([.. paths]);
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); }
    }
}

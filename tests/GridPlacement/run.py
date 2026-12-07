"""Run on Windows with 64-bit Python after building the mod in Release."""
import argparse
import ctypes
import os
import subprocess
from pathlib import Path


def run(game, mod, entry_point):
    here = Path(__file__).resolve().parent
    subprocess.run(["dotnet", "build", str(here / "Probe.csproj"), "-c", "Release",
                    f"-p:GameDir={game}"], check=True)
    os.environ["PMT_GRID_DLL"] = str(mod.resolve(strict=True))
    mono = game / "MonoBleedingEdge"
    managed = game / "Probably Stolen_Data" / "Managed"
    runtime = mono / "EmbedRuntime"
    with os.add_dll_directory(str(runtime)):
        lib = ctypes.CDLL(str(runtime / "mono-2.0-bdwgc.dll"))
        ptr, string, integer = ctypes.c_void_p, ctypes.c_char_p, ctypes.c_int

        def api(name, result, *arguments):
            method = getattr(lib, name)
            method.restype = result
            method.argtypes = arguments
            return method

        api("mono_set_dirs", None, string, string)(os.fsencode(managed), os.fsencode(mono / "etc"))
        api("mono_set_assemblies_path", None, string)(os.fsencode(managed))
        domain = api("mono_jit_init_version", ptr, string, string)(b"grid-test", b"v4.0.30319")

        # HopperHelper initializes a display color before checking inventory eligibility.
        # The standalone Mono host has no Unity renderer. Geometry uses the game DLL.
        @ctypes.CFUNCTYPE(integer, ptr, ptr)
        def parse_color(_text, color):
            ctypes.memset(color, 255, 4)
            return 1

        api("mono_add_internal_call", None, string, ptr)(
            b"UnityEngine.ColorUtility::DoTryParseHtmlColor", ctypes.cast(parse_color, ptr))
        path = here / "bin/Release/netstandard2.1/Probe.dll"
        assembly = api("mono_domain_assembly_open", ptr, ptr, string)(domain, os.fsencode(path))
        image = api("mono_assembly_get_image", ptr, ptr)(assembly)
        get_class = api("mono_class_from_name", ptr, ptr, string, string)
        fixture = get_class(image, b"", b"WindowOrderProbe")
        vtable = api("mono_class_vtable", ptr, ptr, ptr)(domain, fixture)
        field = api("mono_class_get_field_from_name", ptr, ptr, string)
        read_static = api("mono_field_static_get_value", None, ptr, ptr, ptr)
        read_field = api("mono_field_get_value", None, ptr, ptr, ptr)
        core = api("mono_domain_assembly_open", ptr, ptr, string)(domain, os.fsencode(managed / "UnityEngine.CoreModule.dll"))
        core_image = api("mono_assembly_get_image", ptr, ptr)(core)
        id_field = field(get_class(core_image, b"UnityEngine", b"Object"), b"m_CachedPtr")
        root_field, other_field, count_field = [field(fixture, key) for key in (b"Root", b"OtherRoot", b"ChildCount")]

        def object_id(node):
            value = ctypes.c_ssize_t()
            read_field(node, id_field, ctypes.byref(value))
            return value.value

        @ctypes.CFUNCTYPE(ptr, ptr)
        def parent(node):
            value = ptr()
            read_static(vtable, root_field if object_id(node) > 0 else other_field, ctypes.byref(value))
            return value.value

        @ctypes.CFUNCTYPE(integer, ptr)
        def sibling(node):
            return object_id(node) - 1

        @ctypes.CFUNCTYPE(integer, ptr)
        def child_count(node):
            value = integer()
            read_static(vtable, count_field, ctypes.byref(value))
            return value.value

        writes = field(fixture, b"SiblingWrites")
        write_static = api("mono_field_static_set_value", None, ptr, ptr, ptr)

        @ctypes.CFUNCTYPE(None, ptr)
        def move_last(node):
            value = integer()
            read_static(vtable, writes, ctypes.byref(value))
            value.value += 1
            write_static(vtable, writes, ctypes.byref(value))

        add_call = api("mono_add_internal_call", None, string, ptr)
        for method, callback in [(b"GetParent", parent), (b"GetSiblingIndex", sibling), (b"get_childCount", child_count),
                                 (b"SetAsLastSibling", move_last)]:
            add_call(b"UnityEngine.Transform::" + method, ctypes.cast(callback, ptr))
        page_active = False

        @ctypes.CFUNCTYPE(integer, ptr)
        def get_active(_page):
            return int(page_active)

        @ctypes.CFUNCTYPE(None, ptr, integer)
        def set_active(_page, value):
            nonlocal page_active
            page_active = bool(value)
            move_last(_page)

        for method, callback in [(b"get_activeSelf", get_active), (b"SetActive", set_active)]:
            add_call(b"UnityEngine.GameObject::" + method, ctypes.cast(callback, ptr))
        probe = get_class(image, b"", b"Probe")
        method = api("mono_class_get_method_from_name", ptr, ptr, string, integer)(probe, entry_point, 0)
        error = ptr()
        result = api("mono_runtime_invoke", ptr, ptr, ptr, ptr, ctypes.POINTER(ptr))(
            method, None, None, ctypes.byref(error))
        if error.value:
            raise RuntimeError("Mono failed to invoke the placement probe")
        message = api("mono_string_to_utf8", string, ptr)(result).decode()
        print(message)
        return 0 if message.startswith("PASS ") else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=Path("E:/SteamLibrary/steamapps/common/Probably Stolen"))
    parser.add_argument("--mod", type=Path, default=Path(__file__).resolve().parents[2] /
                        "bin/Release/ProbablyMouseTweaks.dll")
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--transfers-only", dest="entry_point", action="store_const", const=b"RunTransfers",
                       help="Compare inventory transfers across released DLLs")
    modes.add_argument("--startup-only", dest="entry_point", action="store_const", const=b"RunStartup",
                       help="Install all patches together as the game loader does")
    parser.set_defaults(entry_point=b"Run")
    args = parser.parse_args()
    raise SystemExit(run(args.game, args.mod, args.entry_point))

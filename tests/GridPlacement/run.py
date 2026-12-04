"""Run on Windows with 64-bit Python after building the mod in Release."""
import argparse
import ctypes
import os
import subprocess
from pathlib import Path


def run(game, mod):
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
        probe = api("mono_class_from_name", ptr, ptr, string, string)(image, b"", b"Probe")
        method = api("mono_class_get_method_from_name", ptr, ptr, string, integer)(probe, b"Run", 0)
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
    args = parser.parse_args()
    raise SystemExit(run(args.game, args.mod))

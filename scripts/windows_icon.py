"""Embed the suite icon using Windows resource APIs (no external editor needed)."""
import ctypes
from ctypes import wintypes
from pathlib import Path
import struct


def set_windows_icon(executable, icon):
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.LoadLibraryExW.argtypes = [wintypes.LPCWSTR, wintypes.HANDLE, wintypes.DWORD]
    kernel.LoadLibraryExW.restype = wintypes.HMODULE
    kernel.FreeLibrary.argtypes = [wintypes.HMODULE]
    callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HMODULE, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_ssize_t)
    kernel.EnumResourceNamesW.argtypes = [wintypes.HMODULE, ctypes.c_void_p, callback_type, ctypes.c_ssize_t]
    kernel.BeginUpdateResourceW.argtypes = [wintypes.LPCWSTR, wintypes.BOOL]
    kernel.BeginUpdateResourceW.restype = wintypes.HANDLE
    kernel.UpdateResourceW.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.c_void_p, wintypes.WORD, ctypes.c_void_p, wintypes.DWORD]
    kernel.EndUpdateResourceW.argtypes = [wintypes.HANDLE, wintypes.BOOL]
    executable = str(Path(executable).resolve())
    module = kernel.LoadLibraryExW(executable, None, 2)
    if not module:
        raise ctypes.WinError(ctypes.get_last_error())
    groups = []
    @callback_type
    def collect(_module, _type, name, _param):
        groups.append(name if name <= 65535 else ctypes.wstring_at(name))
        return True
    try:
        kernel.EnumResourceNamesW(module, 14, collect, 0)
    finally:
        kernel.FreeLibrary(module)
    data = Path(icon).read_bytes()
    reserved, kind, count = struct.unpack_from('<HHH', data)
    if reserved != 0 or kind != 1 or not count:
        raise ValueError('Invalid Windows icon')
    group = data[:6]
    resources = []
    for i in range(count):
        w,h,colors,unused,planes,bits,length,offset = struct.unpack_from('<BBBBHHII',data,6+16*i)
        resource_id = 100+i
        resources.append((resource_id,data[offset:offset+length]))
        group += struct.pack('<BBBBHHIH',w,h,colors,unused,planes,bits,length,resource_id)
    handle = kernel.BeginUpdateResourceW(executable, False)
    if not handle:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        for resource_type, name, payload in [(3,n,p) for n,p in resources]+[(14,n,group) for n in groups or [1]]:
            name_buffer = ctypes.create_unicode_buffer(name) if isinstance(name,str) else None
            name_ptr = ctypes.cast(name_buffer,ctypes.c_void_p) if name_buffer is not None else name
            buffer = ctypes.create_string_buffer(payload)
            if not kernel.UpdateResourceW(handle,resource_type,name_ptr,1033,buffer,len(payload)):
                raise ctypes.WinError(ctypes.get_last_error())
    except BaseException:
        kernel.EndUpdateResourceW(handle,True)
        raise
    if not kernel.EndUpdateResourceW(handle,False):
        raise ctypes.WinError(ctypes.get_last_error())


if __name__ == '__main__':
    import sys
    set_windows_icon(*sys.argv[1:])

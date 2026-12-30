# Performance Mode: Signatures & Game Updates

## Overview

The Performance options (Settings > Multibox, `/mop performance`) write to game memory that ClientStructs does not map.

Addresses below are from game version **2026.11.25.0000.0000**, with the image base `0x140000000`. They change with every update: use them only to compare with an old executable.

### Relevant Files
* `MasterOfPuppets/Game/Interop/Signatures.cs`: the signatures, with all the others of the plugin (`Signatures.CanUseChatMenus` and `Signatures.LockTarget`).
* `MasterOfPuppets/Game/PerformanceUiManager.cs`: masks and the code that applies the options.
* `MasterOfPuppets/Game/ClientStructsUiExtensions.cs`: the structs with the unmapped fields.
* `MasterOfPuppets/Game/PerformanceUiMonitor.cs`: reads the state for the **Performance Ui** tab of the Debug window. It never writes.

---

## 1. What Each Option Depends On

| Option | Protected by a signature | Also depends on |
|---|---|---|
| Chat context menus | `CanUseChatMenus` | `UIInputModuleEx.Flags`, `RequiredMask` |
| Target | `LockTarget` | `TargetSystemEx.Flags`, `TargetLockBit` |
| Nameplates | None | `UIModule.ToggleUi`, `RaptureAtkUnitManager.UiFlags` and `RaptureShellModule.IsTextCommandUnavailable` from ClientStructs, `PerformanceHiddenUi` |

The signatures are never called or hooked. They are a safety check: the field offsets are written in their bytes, so when an update moves a field the signature stops matching and the option is disabled instead of writing to the wrong address.

---

## 2. The Functions

### 2.1 `CanUseChatMenus` (`0x140780250`)

```text
F6 41 16 01 74 ?? 32 C0 C3 0F B6 41 14 24 A4 3C A4 0F 94 C0 C3
```
```asm
test  byte ptr [rcx+16h], 1      ; Block, bit 0
je    short check
xor   al, al
ret
check:
movzx eax, byte ptr [rcx+14h]    ; Flags
and   al, 0A4h                   ; RequiredMask
cmp   al, 0A4h
sete  al
ret
```

* **What it does**: returns whether the chat may open its menus. `rcx` is the `UIInputModule`.
* **How to find it**: 18 of its 19 callers are in `AgentChatLog`. This signature of one caller is a call to it:
  ```text
  E8 ?? ?? ?? ?? 84 C0 48 8B CB 0F 94 C2 E8 ?? ?? ?? ?? 48 8B 4B 10
  ```
* **Fixed on purpose**: `16` and `14` (offsets), `A4` (mask).
* **Wildcard**: the jump distance.

### 2.2 `LockTarget` (`0x140628F40`)

```text
80 89 35 01 00 00 20 33 C0 48 89 81 ?? ?? ?? ?? 48 89 81 ?? ?? ?? ?? C3
```
```asm
or    byte ptr [rcx+135h], 20h   ; Flags |= TargetLockBit
xor   eax, eax
mov   [rcx+0D0h], rax
mov   [rcx+0D8h], rax
ret
```

* **What it does**: locks the target. `rcx` is the `TargetSystem`. While the bit is set the game refuses target changes.
* **How to find it**: `AgentPerformanceMode` calls it when performance mode opens, after hiding the UI groups. The function that removes the lock (`and byte ptr [rcx+135h], 0DFh`) comes right after it.
* **Fixed on purpose**: `35 01 00 00` (offset), `20` (bit).
* **Wildcards**: the offsets of two fields the plugin does not use.

---

## 3. After a Game Update

1. Update Dalamud and ClientStructs, then rebuild.
2. Check that both signatures still match. When one does not, its checkbox is disabled and the log has a warning starting with `[PerformanceUi]`. The script in section 5 checks the executable without starting the game.
3. Test the three options in game, even when both match: the functions can stay the same while the game changes something else. The **Performance Ui** debug tab shows the current state, and **Record changes** logs what the game writes when performance mode opens and closes.

---

## 4. When Something Breaks

### 4.1 A signature does not match
1. Open the new executable in IDA or Ghidra and apply the updated ClientStructs `ida/data.yml`.
2. Find the function again with the hints in section 2.
3. Compare it with the assembly above:

| What changed | What to update |
|---|---|
| A field offset | The signature **and** the matching struct in `ClientStructsUiExtensions.cs`, together |
| The mask or the bit | The signature and `RequiredMask` / `TargetLockBit` in `PerformanceUiManager.cs` |
| Only registers or instruction order | The signature in `Signatures.cs` |
| The logic | Analyze it again: new bytes alone are not enough |

4. Keep the offsets and masks the plugin uses fixed. **Do not replace them with `??` to make the signature match**: that removes the protection against writing to the wrong address.
5. Check that the new signature matches exactly once.
6. Update the game version in this document and in `ClientStructsUiExtensions.cs`.

### 4.2 The signatures match but an option does nothing
* **Chat menus**: see which row says **BLOCKS** in the debug tab. The chat also needs `Block` bit 0 clear and both UI lock states to pass, and the plugin does not change those.
* **Nameplates**: they are only shown when exactly the groups in `PerformanceHiddenUi` (`0x16`: Hud, Nameplates and ActionBars) are hidden. If **Hidden UI groups** shows another value during a performance, with the option off, update the constant.

`RaptureAtkModuleEx` (`0x82D0`, `0x82D4`) is only read by the debug tab and has no signature. After an update it can show wrong values without affecting the options.

---

## 5. Checking the Signatures

Python 3, no packages needed. It only reads the executable. Copy the signatures from `Signatures.cs` if they changed.

```python
import re, struct, sys

SIGS = {
    "CanUseChatMenus": "F6 41 16 01 74 ?? 32 C0 C3 0F B6 41 14 24 A4 3C A4 0F 94 C0 C3",
    "LockTarget": "80 89 35 01 00 00 20 33 C0 48 89 81 ?? ?? ?? ?? 48 89 81 ?? ?? ?? ?? C3",
    "caller of CanUseChatMenus": "E8 ?? ?? ?? ?? 84 C0 48 8B CB 0F 94 C2 E8 ?? ?? ?? ?? 48 8B 4B 10",
}

data = open(sys.argv[1], "rb").read()
pe = struct.unpack_from("<I", data, 0x3C)[0]
count, opt = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
for i in range(count):
    header = pe + 24 + opt + i * 40
    if data[header:header + 8].rstrip(b"\0") == b".text":
        _, rva, size, raw = struct.unpack_from("<IIII", data, header + 8)
        break
text, base = data[raw:raw + size], 0x140000000 + rva

for name, sig in SIGS.items():
    pattern = b"".join(b"." if t == "??" else re.escape(bytes([int(t, 16)])) for t in sig.split())
    hits = [m.start() for m in re.finditer(b"(?=" + pattern + b")", text, re.S)]
    print(f"{'OK  ' if len(hits) == 1 else 'FAIL'} {name}: {len(hits)} match(es)")
    for hit in hits[:5]:
        target = hit
        if sig.startswith("E8"):  # follow the call
            target = hit + 5 + struct.unpack_from("<i", text, hit + 1)[0]
        print(f"     {base + target:#x}: {text[target:target + 32].hex(' ').upper()}")
```

```text
python check.py "<game folder>\game\ffxiv_dx11.exe"
```

Expected: each one matches once, and the caller prints the same address as `CanUseChatMenus`. When `CanUseChatMenus` fails but the caller matches, the bytes printed for the caller are the changed function.

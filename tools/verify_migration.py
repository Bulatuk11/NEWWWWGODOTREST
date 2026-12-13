#!/usr/bin/env python3
import os, re, json, sqlite3

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
errors = []
warnings = []

def check_res_path(res_path: str, src: str):
    if "{" in res_path or "}" in res_path:
        return  # interpolated template path
    rel = res_path.replace("res://", "")
    full = os.path.join(ROOT, rel)
    if not os.path.exists(full):
        errors.append(f"Missing res:// path '{res_path}' referenced in {src}")

# 1. Validate project.godot & .tscn files
for dirpath, _, files in os.walk(ROOT):
    if any(skip in dirpath for skip in ("/.godot", "/bin", "/obj", "/tools")):
        continue
    for fn in files:
        full = os.path.join(dirpath, fn)
        rel = os.path.relpath(full, ROOT)
        if fn == "project.godot" or fn.endswith(".tscn"):
            txt = open(full, "r", encoding="utf-8").read()
            for m in re.findall(r'res://[^\s"\'\)\]]+', txt):
                check_res_path(m, rel)
            if fn.endswith(".tscn"):
                ext_cnt = len(re.findall(r'^\[ext_resource ', txt, re.M))
                sub_cnt = len(re.findall(r'^\[sub_resource ', txt, re.M))
                m_ls = re.search(r'load_steps=(\d+)', txt)
                if m_ls:
                    expected = ext_cnt + sub_cnt + 1
                    got = int(m_ls.group(1))
                    if got != expected:
                        errors.append(f"{rel}: load_steps={got}, expected {expected}")

# 2. Validate all C# scripts
cs_files = []
for dirpath, _, files in os.walk(os.path.join(ROOT, "scripts")):
    for fn in files:
        if fn.endswith(".cs"):
            cs_files.append(os.path.join(dirpath, fn))

for full in sorted(cs_files):
    rel = os.path.relpath(full, ROOT)
    txt = open(full, "r", encoding="utf-8").read()
    # Brace balance (strip strings & comments in proper lexer order)
    clean = re.sub(r'\$?"(?:\\.|[^"\\])*"', '""', txt)
    clean = re.sub(r"'(?:\\.|[^'\\])*'", "''", clean)
    clean = re.sub(r'//.*', '', clean)
    if clean.count("{") != clean.count("}"):
        errors.append(f"{rel}: unbalanced braces ({clean.count('{')} vs {clean.count('}')})")
    # Check static res:// references
    for m in re.findall(r'"(res://[^"]+)"', txt):
        check_res_path(m, rel)
    # Check stubs/TODOs
    if re.search(r'\b(TODO|FIXME|NotImplementedException)\b', txt):
        errors.append(f"{rel}: contains TODO/NotImplementedException")
    # Check Godot Environment collision
    if "using System.Environment" in txt:
        errors.append(f"{rel}: imports System.Environment (collides with Godot.Environment)")
    # Check Godot 4.3 .NET / .NET 8 pitfalls
    if re.search(r'\bMathF\.Hypot\b', txt):
        errors.append(f"{rel}: uses MathF.Hypot (not available in .NET 8; use GameMath.Hypot)")
    if re.search(r'\bBaseMaterial3D\.ShadingMode\.', txt):
        errors.append(f"{rel}: uses BaseMaterial3D.ShadingMode.* (use BaseMaterial3D.ShadingModeEnum.*)")
    if re.search(r'\.(AOEnabled|AOTexture)\b', txt):
        errors.append(f"{rel}: uses wrong AO casing (use AoEnabled / AoTexture)")
    if re.search(r'\bViewport\.Msaa\.Msaa\d+X\b', txt):
        errors.append(f"{rel}: uses Viewport.Msaa.Msaa*X uppercase suffix")
    if re.search(r'\bAnchorsPreset\s*=', txt):
        errors.append(f"{rel}: assigns AnchorsPreset property directly (use SetAnchorsPreset)")

# Check event Action<...> arity vs ?.Invoke(...) arity across all C# scripts
declared_events = {}
for full in sorted(cs_files):
    rel = os.path.relpath(full, ROOT)
    txt = open(full, "r", encoding="utf-8").read()
    for m in re.finditer(r'public\s+event\s+Action(?:<([^>]+)>)?\??\s+(\w+)\s*;', txt):
        args = [a.strip() for a in m.group(1).split(",")] if m.group(1) else []
        declared_events[m.group(2)] = (len(args), rel)
for full in sorted(cs_files):
    rel = os.path.relpath(full, ROOT)
    txt = open(full, "r", encoding="utf-8").read()
    for m in re.finditer(r'(\w+)\?\.Invoke\(([^;]*)\)', txt):
        ename = m.group(1)
        if ename not in declared_events:
            continue
        raw = m.group(2).strip()
        depth, cnt = 0, (1 if raw else 0)
        for ch in raw:
            if ch in "([<": depth += 1
            elif ch in ")]>": depth -= 1
            elif ch == "," and depth == 0: cnt += 1
        expected_cnt, decl_rel = declared_events[ename]
        if cnt != expected_cnt:
            errors.append(f"{rel}: {ename}?.Invoke has {cnt} args, declared with {expected_cnt} in {decl_rel}")

# 3. Validate JSON configs
json_dir = os.path.join(ROOT, "data")
for fn in sorted(os.listdir(json_dir)):
    full = os.path.join(json_dir, fn)
    if fn.endswith(".json"):
        try:
            json.load(open(full, "r", encoding="utf-8"))
        except Exception as e:
            errors.append(f"data/{fn}: invalid JSON ({e})")
    elif fn.endswith(".db"):
        try:
            con = sqlite3.connect(full)
            res = con.execute("PRAGMA quick_check;").fetchone()
            con.close()
            if not res or res[0] != "ok":
                errors.append(f"data/{fn}: SQLite check failed ({res})")
        except Exception as e:
            errors.append(f"data/{fn}: SQLite error ({e})")

# 4. Count assets and check headers
counts = {"glb": 0, "png": 0, "svg": 0, "mp3": 0, "jpg": 0, "gdshader": 0}
for dirpath, _, files in os.walk(os.path.join(ROOT, "assets")):
    for fn in files:
        full = os.path.join(dirpath, fn)
        ext = fn.rsplit(".", 1)[-1].lower()
        if ext in counts:
            counts[ext] += 1
        with open(full, "rb") as f:
            hdr = f.read(8)
        if ext == "glb" and hdr[:4] != b"glTF":
            errors.append(f"{full}: invalid GLB header")
        elif ext == "png" and hdr[:8] != b"\x89PNG\r\n\x1a\n":
            errors.append(f"{full}: invalid PNG header")

print(f"Checked {len(cs_files)} C# scripts, assets={counts}")
if warnings:
    print("Warnings:", warnings)
if errors:
    print("ERRORS:")
    for e in errors:
        print(" -", e)
    raise SystemExit(1)
print("ALL STATIC VERIFICATION CHECKS PASSED (0 errors).")

#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Worst Class Ever —— Android 移植补丁应用器

用法（在工程根目录，或指定路径）：
    python apply_patch.py --project "D:\\WorstClassEver_Unity"
    python apply_patch.py --project . --no-steam      # 只打触屏补丁

做三件事：
  1. InputManager.ReadMovementDirection  -> 摇杆方向
  2. InputManager.ReadActionButton/Down/Up -> 按钮轮询
  3. 追加 TouchBroadcastAxis / TouchSendMsg 两个公开入口
  4. （可选）SteamManager.Awake 在移动端直接跳过 Steam 初始化

脚本可重复执行：已打过的位置会跳过。
"""
import argparse
import os
import shutil
import sys

SCRIPT_REL = os.path.join("Assets", "Scripts", "Assembly-CSharp")


def read(path):
    with open(path, "r", encoding="utf-8-sig", errors="replace") as f:
        return f.read()


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def patch_input_manager(path):
    src = read(path)
    orig = src
    notes = []

    # --- 1. 移动方向 ---
    anchor = "internal Vector3 ReadMovementDirection()\n\t{\n"
    if "TouchInputBridge.MoveDirection" in src:
        notes.append("移动方向：已打过")
    elif anchor in src:
        src = src.replace(
            anchor,
            anchor + "\t\tif (TouchInputBridge.Active) return TouchInputBridge.MoveDirection;\n",
            1,
        )
        notes.append("移动方向：OK")
    else:
        notes.append("移动方向：未找到锚点（可能已被改过，手动处理）")

    # --- 2. 按钮轮询 ---
    button_hooks = [
        ("internal bool ReadActionButton(string action)\n\t{\n",
         "if (TouchInputBridge.Active && TouchInputBridge.TryGetButton(action, out bool __touch)) return __touch;"),
        ("internal bool ReadActionButtonDown(string action)\n\t{\n",
         "if (TouchInputBridge.Active && TouchInputBridge.TryGetButtonDown(action, out bool __touch)) return __touch;"),
        ("internal bool ReadActionButtonUp(string action)\n\t{\n",
         "if (TouchInputBridge.Active && TouchInputBridge.TryGetButtonUp(action, out bool __touch)) return __touch;"),
    ]
    for anchor, hook in button_hooks:
        name = anchor.split(" ")[-2].split("(")[0]
        if "__touch" in src and anchor in src and hook in src:
            notes.append("%s：已打过" % name)
            continue
        if anchor in src:
            src = src.replace(anchor, anchor + "\t\t" + hook + "\n", 1)
            notes.append("%s：OK" % name)
        else:
            notes.append("%s：未找到锚点" % name)

    # --- 3. 公开注入入口 ---
    if "TouchBroadcastAxis" in src:
        notes.append("注入入口：已存在")
    else:
        idx = src.rstrip().rfind("}")
        if idx < 0:
            notes.append("注入入口：文件结构异常")
        else:
            inject = (
                "\n\t// ===== Android 移植补丁：触屏注入入口 =====\n"
                "\tpublic void TouchBroadcastAxis(eCmdType command, float delta)\n"
                "\t{\n"
                "\t\tBroadcastAxisInput(command, delta);\n"
                "\t}\n\n"
                "\tpublic void TouchSendMsg(eCmdType command, eClickType click, float holdTime)\n"
                "\t{\n"
                "\t\tSendMsg(command, click, holdTime);\n"
                "\t}\n"
            )
            src = src[:idx] + inject + src[idx:]
            notes.append("注入入口：OK")

    if src != orig:
        shutil.copy2(path, path + ".bak")
        write(path, src)
    return notes


def patch_steam_manager(path):
    src = read(path)
    orig = src
    anchor = "UnityEngine.Object.DontDestroyOnLoad(base.gameObject);\n"
    if "移植补丁：移动端跳过 Steam" in src:
        return ["SteamManager：已打过"]
    if anchor not in src:
        return ["SteamManager：未找到锚点，请手动在 Awake 里 return"]
    inject = (
        anchor
        + "\t\t// ===== 移植补丁：移动端跳过 Steam（无客户端，避免 DllNotFound 闪退）=====\n"
        + "\t\tif (Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer)\n"
        + "\t\t{\n"
        + "\t\t\tDebug.LogWarning(\"[Port] Steam 在移动端不可用，跳过 SteamAPI 初始化\");\n"
        + "\t\t\treturn;\n"
        + "\t\t}\n"
    )
    src = src.replace(anchor, inject, 1)
    shutil.copy2(path, path + ".bak")
    write(path, src)
    return ["SteamManager：OK"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--project", default=".", help="Unity 工程根目录（含 Assets）")
    ap.add_argument("--no-steam", action="store_true", help="不打 Steam 补丁")
    args = ap.parse_args()

    scripts = os.path.join(args.project, SCRIPT_REL)
    if not os.path.isdir(scripts):
        print("[X] 找不到 %s，请确认 --project 指向工程根目录" % scripts)
        return 2

    im = os.path.join(scripts, "InputManager.cs")
    if not os.path.isfile(im):
        print("[X] 缺少 InputManager.cs")
        return 2

    print("=== 触屏补丁 ===")
    for line in patch_input_manager(im):
        print("  " + line)

    if not args.no_steam:
        sm = os.path.join(scripts, "SteamManager.cs")
        print("=== Steam 补丁 ===")
        if os.path.isfile(sm):
            for line in patch_steam_manager(sm):
                print("  " + line)
        else:
            print("  跳过：未找到 SteamManager.cs")

    print("\n完成。补丁文件已备份为 *.cs.bak。")
    return 0


if __name__ == "__main__":
    sys.exit(main())

#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Worst Class Ever —— 本地一键重建 Unity 工程

作用：用你电脑上的游戏文件（Worst Class Ever_Data），配合 AssetRipper 自动
导出完整 Unity 工程，再把本包里的脚本/插件/配置/触屏补丁覆盖进去。

前置：
  1. 已安装 Python 3.8+
  2. 已下载 AssetRipper 2.0.0（Windows 版解压即可）
  3. 已把游戏 exe 解压成文件夹（里面能看到 "Worst Class Ever_Data"）

用法：
  python rebuild_project.py ^
      --game "D:\\Games\\Worst Class Ever" ^
      --assetripper "D:\\Tools\\AssetRipper\\AssetRipper.GUI.Free.exe" ^
      --out "D:\\WorstClassEver_Unity"

  # 只导出不覆盖：加 --no-overlay
  # 输出目录已存在时：加 --force
"""
import argparse
import os
import shutil
import subprocess
import sys
import time
import urllib.parse
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
PACK = os.path.dirname(HERE)
CORE = os.path.join(PACK, "ProjectCore")
PATCHES = os.path.join(PACK, "Patches")


def log(msg):
    print(msg, flush=True)


def wait_ready(port, timeout=180):
    url = "http://127.0.0.1:%d/" % port
    end = time.time() + timeout
    while time.time() < end:
        try:
            with urllib.request.urlopen(url, timeout=3) as r:
                if r.status == 200:
                    return True
        except Exception:
            time.sleep(1.5)
    return False


def post(port, path, data, timeout=None):
    body = urllib.parse.urlencode(data).encode()
    req = urllib.request.Request("http://127.0.0.1:%d%s" % (port, path), data=body, method="POST")
    req.add_header("Content-Type", "application/x-www-form-urlencoded")
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.status, r.read()[:400]


def find_data_dir(game):
    for name in os.listdir(game):
        if name.endswith("_Data") and os.path.isdir(os.path.join(game, name)):
            return os.path.join(game, name)
    return None


def copytree(src, dst):
    if not os.path.isdir(src):
        return 0
    n = 0
    for root, _, files in os.walk(src):
        rel = os.path.relpath(root, src)
        target = os.path.join(dst, rel) if rel != "." else dst
        os.makedirs(target, exist_ok=True)
        for f in files:
            shutil.copy2(os.path.join(root, f), os.path.join(target, f))
            n += 1
    return n


def overlay(root):
    log("覆盖核心包 ...")
    n1 = copytree(os.path.join(CORE, "Assets", "Scripts"), os.path.join(root, "Assets", "Scripts"))
    n2 = copytree(os.path.join(CORE, "Assets", "Plugins"), os.path.join(root, "Assets", "Plugins"))
    n3 = copytree(os.path.join(CORE, "ProjectSettings"), os.path.join(root, "ProjectSettings"))
    os.makedirs(os.path.join(root, "Packages"), exist_ok=True)
    shutil.copy2(os.path.join(CORE, "Packages", "manifest.json"),
                 os.path.join(root, "Packages", "manifest.json"))

    n4 = copytree(os.path.join(PATCHES, "Touch"), os.path.join(root, "Assets", "Scripts", "PortTouch"))
    n5 = copytree(os.path.join(PATCHES, "Editor"), os.path.join(root, "Assets", "Editor"))
    log("  scripts=%d plugins=%d settings=%d touch=%d editor=%d" % (n1, n2, n3, n4, n5))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--game", required=True, help="含 'Worst Class Ever_Data' 的游戏目录")
    ap.add_argument("--assetripper", required=True, help="AssetRipper.GUI.Free.exe 路径")
    ap.add_argument("--out", required=True, help="工程输出目录")
    ap.add_argument("--port", type=int, default=5000)
    ap.add_argument("--no-overlay", action="store_true")
    ap.add_argument("--no-steam-patch", action="store_true")
    ap.add_argument("--force", action="store_true")
    args = ap.parse_args()

    if not os.path.isdir(args.game):
        log("[X] 游戏目录不存在: " + args.game)
        return 2
    data = find_data_dir(args.game)
    if not data:
        log("[X] 目录里找不到 *_Data 文件夹，请先完整解压游戏 exe")
        return 2
    if not os.path.isfile(args.assetripper):
        log("[X] 找不到 AssetRipper: " + args.assetripper)
        return 2

    out = os.path.abspath(args.out)
    if os.path.isdir(out) and os.listdir(out) and not args.force:
        log("[X] 输出目录非空，加 --force 覆盖: " + out)
        return 2
    os.makedirs(out, exist_ok=True)

    log("启动 AssetRipper（端口 %d）..." % args.port)
    proc = subprocess.Popen([args.assetripper, "--headless", "--port", str(args.port)],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    try:
        if not wait_ready(args.port):
            log("[X] AssetRipper 未能在 180 秒内就绪")
            return 3

        log("加载游戏资源（约 1~3 分钟）...")
        status, body = post(args.port, "/LoadFile", {"path": args.game}, timeout=1800)
        log("  HTTP %s %s" % (status, body[:120]))

        log("导出 Unity 工程（约 3~10 分钟，占用 5 GB 左右）...")
        t0 = time.time()
        status, body = post(args.port, "/Export/UnityProject", {"path": out}, timeout=7200)
        log("  HTTP %s，用时 %.0f 秒" % (status, time.time() - t0))
    finally:
        if proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=10)
            except Exception:
                proc.kill()

    root = os.path.join(out, "ExportedProject")
    if not os.path.isdir(os.path.join(root, "Assets")):
        root = out
    if not os.path.isdir(os.path.join(root, "Assets")):
        log("[X] 导出目录结构异常，请检查 " + out)
        return 4

    log("导出完成: " + root)
    if not args.no_overlay:
        overlay(root)

        cmd = [sys.executable, os.path.join(HERE, "apply_patch.py"), "--project", root]
        if args.no_steam_patch:
            cmd.append("--no-steam")
        log("应用补丁 ...")
        subprocess.call(cmd)

    log("")
    log("=" * 62)
    log("完成。接下来：")
    log("  1. Unity Hub 安装 2022.3.62f3 + Android Build Support(SDK/NDK/JDK)")
    log("  2. 用该版本打开: " + root)
    log("  3. 菜单『移植 → 2. 构建 APK』")
    log("=" * 62)
    return 0


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        try:
            sys.stdout.reconfigure(encoding="utf-8")
        except Exception:
            pass
    sys.exit(main())

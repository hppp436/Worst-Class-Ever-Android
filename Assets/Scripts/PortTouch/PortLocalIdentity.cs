using System;
using System.Globalization;
using UnityEngine;

/// <summary>
/// 移植补丁：移动端无 Steam 客户端时使用的本地稳定身份占位。
/// 所有 Steam 身份校验在移动端都以这个固定 ID 为准，避免读取不到 Steam 而被踢出房间。
/// </summary>
public static class PortLocalIdentity
{
    // 固定为一个合法格式的 Steam 个号 ID（76561198000000001 段），仅用于本地/局域网联机占位，不对应真实账号。
    public const ulong LocalSteamId = 76561198000000001UL;

    public static string LocalSteamIdString => LocalSteamId.ToString(CultureInfo.InvariantCulture);
}

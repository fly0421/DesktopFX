using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DesktopFX.Services;

/// <summary>
/// 内置内存清理:
/// - TrimWorkingSets 不需要管理员权限,清理当前用户能访问的进程工作集;
/// - DeepClean 在管理员助手进程里执行工作集回收 + 待机列表清理。
/// </summary>
internal static class MemoryCleanup
{
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;
    private const int MemoryPurgeLowPriorityStandbyList = 5;

    private const uint ProcessSetQuota = 0x0100;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x0002;

    // 桌面渲染、任务栏和关键系统进程不参与工作集回收,避免清理瞬间卡顿。
    private static readonly HashSet<string> SkipProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Glimmer",
        "dwm",
        "explorer",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "TextInputHost",
        "System",
        "Idle",
        "Registry",
        "csrss",
        "wininit",
        "winlogon",
        "services",
        "lsass",
        "smss",
        "fontdrvhost",
    };

    /// <summary>管理员助手入口。</summary>
    public static bool RunHelper() => DeepClean();

    /// <summary>清理当前用户可访问进程的工作集,无需管理员权限。</summary>
    public static int TrimWorkingSets()
    {
        int trimmed = 0;

        Process[] processes;
        try { processes = Process.GetProcesses(); }
        catch { return 0; }

        int self = Environment.ProcessId;

        foreach (Process process in processes)
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                if (process.Id == self) continue;
                if (SkipProcessNames.Contains(process.ProcessName)) continue;

                handle = OpenProcess(ProcessSetQuota | ProcessQueryLimitedInformation, false, process.Id);
                if (handle == IntPtr.Zero) continue;
                if (EmptyWorkingSet(handle)) trimmed++;
            }
            catch
            {
                // 忽略单个进程的失败
            }
            finally
            {
                if (handle != IntPtr.Zero) CloseHandle(handle);
            }
        }

        return trimmed;
    }

    /// <summary>管理员深度清理,需要管理员权限。</summary>
    public static bool DeepClean()
    {
        // 助手本身降到普通以下优先级,避免和桌面渲染抢 CPU。
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch { }

        // 让点击后的状态提示先渲染一帧,再做清理。
        try { Thread.Sleep(200); }
        catch { }

        bool ok = false;

        try { ok |= EnablePrivilege("SeProfileSingleProcessPrivilege"); }
        catch { }

        // 不再使用系统级 EmptyAllWorkingSets,避免把 Glimmer/DWM/Explorer
        // 的工作集一起清掉造成掉帧;改为跳过关键进程逐个回收。
        try
        {
            TrimWorkingSets();
            ok = true;
        }
        catch { }

        try { ok |= PurgeStandby(MemoryPurgeLowPriorityStandbyList); }
        catch { }

        try { ok |= PurgeStandby(MemoryPurgeStandbyList); }
        catch { }

        return ok;
    }

    private static bool PurgeStandby(int command)
    {
        return NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int)) == 0;
    }

    private static bool EnablePrivilege(string name)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out IntPtr token))
        {
            return false;
        }

        try
        {
            if (!LookupPrivilegeValue(null, name, out LUID luid)) return false;

            var state = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Privilege = new LUID_AND_ATTRIBUTES
                {
                    Luid = luid,
                    Attributes = SePrivilegeEnabled,
                },
            };

            return AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero)
                   && Marshal.GetLastWin32Error() == 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID_AND_ATTRIBUTES
    {
        public LUID Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID_AND_ATTRIBUTES Privilege;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr process);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int infoClass, ref int info, int length);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out LUID luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll,
        ref TOKEN_PRIVILEGES newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);
}

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace InPro.Services;

public class HotkeyService : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID = 9001;

    private readonly Window _window;
    private HwndSource? _source;
    private bool _registered;

    public event Action? Pressed;

    public HotkeyService(Window window)
    {
        _window = window;
    }

    public void Register(string hotkey)
    {
        var hwnd = new WindowInteropHelper(_window).EnsureHandle();
        Unregister();

        var (mod, vk) = Parse(hotkey);
        if (vk == 0) return;

        _registered = RegisterHotKey(hwnd, HOTKEY_ID, mod, vk);
        if (_registered)
        {
            _source = HwndSource.FromHwnd(hwnd);
            _source?.AddHook(WndProc);
        }
    }

    public void Unregister()
    {
        var hwnd = new WindowInteropHelper(_window).EnsureHandle();
        if (_registered)
        {
            UnregisterHotKey(hwnd, HOTKEY_ID);
            _registered = false;
        }
        _source?.RemoveHook(WndProc);
        _source = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static (uint mod, uint vk) Parse(string hotkey)
    {
        uint mod = 0;
        var parts = hotkey.Split('+');
        for (var i = 0; i < parts.Length - 1; i++)
        {
            mod |= parts[i].Trim() switch
            {
                "Ctrl" => 0x0002u,
                "Alt" => 0x0001u,
                "Shift" => 0x0004u,
                "Win" => 0x0008u,
                _ => 0
            };
        }
        var keyStr = parts[^1].Trim();
        var vk = keyStr switch
        {
            "Oem3" or "Oemtilde" => 0xC0u,
            "Space" => 0x20u,
            _ => TryParseVk(keyStr)
        };
        return (mod, vk);
    }

    private static uint TryParseVk(string key)
    {
        try
        {
            var converter = new KeyConverter();
            var obj = converter.ConvertFromString(key);
            if (obj != null)
                return (uint)KeyInterop.VirtualKeyFromKey((Key)obj);
        }
        catch { }
        return 0;
    }

    public void Dispose()
    {
        Unregister();
    }
}

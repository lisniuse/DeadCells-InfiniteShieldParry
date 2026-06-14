using dc.tool;
using dc.tool.weap;
using HaxeProxy.Runtime;
using ModCore.Events.Interfaces.Game.Hero;
using ModCore.Menu;
using ModCore.Mods;
using ModCore.Modules;
using ModCore.Utilities;
using System.Globalization;
using System.Text.Json;
using IOFile = System.IO.File;
using IOPath = System.IO.Path;
using Options = dc.ui.Options;

namespace InfiniteShieldParry;

// InfiniteShieldParry / 无限盾反。
// 目标：玩家用盾牌成功弹反后，不再等待原版的防御反击间隔，可以立刻再次盾反。
public sealed class ModEntry(ModInfo info) : ModBase(info),
    IModMenu,
    IOnHeroUpdate,
    IOnHeroInit,
    IOnHeroDispose
{
    private const double ConfigReloadIntervalSeconds = 1.0;

    private static string? _debugLogPath;
    private static string? _configPath;
    private static DateTime _configLastWriteTimeUtc;
    private static double _configReloadTimer;

    private static bool _enabled = true;

    public override void Initialize()
    {
        _debugLogPath = Info.ModRoot?.GetFilePath("moddbg.log");
        _configPath = Info.ModRoot?.GetFilePath("config.json");

        DebugLog("Initialize InfiniteShieldParry.");
        ReloadConfigIfChanged(force: true);

        // 实测真正限制连续盾反的是 Weapon 通用执行/取消/连招层，而不是盾牌技能参数或装备冷却。
        // 因此这里只保留这组关键 hook，避免过度改动原版盾牌本体逻辑。
        Hook_Weapon._executeImpl += HookWeaponExecuteImpl;
        Hook_Weapon.onExecute += HookWeaponOnExecute;
        Hook_Weapon.canStartChargeEarly += HookWeaponCanStartChargeEarly;
        Hook_Weapon.canComboNextSkillEarly += HookWeaponCanComboNextSkillEarly;
        Hook_Weapon.canCancel += HookWeaponCanCancel;
        Hook_Weapon.tryToCancel += HookWeaponTryToCancel;
        Hook_Weapon.setCycleLossCD += HookWeaponSetCycleLossCd;
        Hook_Weapon.hasCycleLossCD += HookWeaponHasCycleLossCd;

        Logger.Information("InfiniteShieldParry initialized.");
    }

    public string GetName()
    {
        return Localize("无限盾反", "Infinite Shield Parry");
    }

    public string? GetSubText()
    {
        return _enabled
            ? Localize("已启用", "Enabled")
            : Localize("已关闭", "Disabled");
    }

    public void BuildMenu(Options options)
    {
        options.title.set_text(Localize("无限盾反", "Infinite Shield Parry").AsHaxeString());
        options.createScroller(1);
        var flow = options.scrollerFlow;

        options.addToggleWidget(Localize("启用 MOD", "Enable Mod").AsHaxeString(),
            Localize("盾牌成功弹反后立刻允许再次弹反。", "Allow shield parries to chain immediately after a successful parry.").AsHaxeString(), () =>
        {
            _enabled = !_enabled;
            SaveConfig();
            DebugLog($"Enabled changed: {_enabled}");
            return _enabled;
        }, Ref<bool>.In(_enabled), flow);

        options.addSimpleWidget(Localize("配置文件", "Config File").AsHaxeString(), SafeToString(_configPath).AsHaxeString(), () => { }, Ref<int>.In(0), flow);
    }

    void IOnHeroInit.OnHeroInit()
    {
        DebugLog("Hero initialized.");
    }

    void IOnHeroUpdate.OnHeroUpdate(double dt)
    {
        _configReloadTimer -= dt;
        if (_configReloadTimer > 0) return;

        _configReloadTimer = ConfigReloadIntervalSeconds;
        ReloadConfigIfChanged(force: false);
    }

    void IOnHeroDispose.OnHeroDispose()
    {
        DebugLog("Hero disposed.");
    }

    private static void HookWeaponExecuteImpl(Hook_Weapon.orig__executeImpl orig, Weapon self, double chargedRatio)
    {
        if (_enabled)
        {
            UnlockShieldWeapon(self, "weapon.executeImpl.before");
        }

        orig(self, chargedRatio);

        if (_enabled)
        {
            UnlockShieldWeapon(self, "weapon.executeImpl.after");
        }
    }

    private static bool HookWeaponOnExecute(Hook_Weapon.orig_onExecute orig, Weapon self)
    {
        if (_enabled)
        {
            UnlockShieldWeapon(self, "weapon.onExecute.before");
        }

        var result = orig(self);

        if (_enabled)
        {
            UnlockShieldWeapon(self, "weapon.onExecute.after");
        }

        return result;
    }

    private static bool HookWeaponCanStartChargeEarly(Hook_Weapon.orig_canStartChargeEarly orig, Weapon self)
    {
        if (_enabled && IsShieldWeapon(self))
        {
            UnlockShieldWeapon(self, "weapon.canStartChargeEarly");
            return true;
        }

        return orig(self);
    }

    private static bool HookWeaponCanComboNextSkillEarly(Hook_Weapon.orig_canComboNextSkillEarly orig, Weapon self)
    {
        if (_enabled && IsShieldWeapon(self))
        {
            UnlockShieldWeapon(self, "weapon.canComboNextSkillEarly");
            return true;
        }

        return orig(self);
    }

    private static bool HookWeaponCanCancel(Hook_Weapon.orig_canCancel orig, Weapon self)
    {
        if (_enabled && IsShieldWeapon(self))
        {
            UnlockShieldWeapon(self, "weapon.canCancel");
            return true;
        }

        return orig(self);
    }

    private static bool HookWeaponTryToCancel(Hook_Weapon.orig_tryToCancel orig, Weapon self, bool forced)
    {
        if (_enabled && IsShieldWeapon(self))
        {
            UnlockShieldWeapon(self, $"weapon.tryToCancel.before forced={forced}");
            var result = orig(self, true);
            UnlockShieldWeapon(self, $"weapon.tryToCancel.after result={result}");
            return true;
        }

        return orig(self, forced);
    }

    private static void HookWeaponSetCycleLossCd(Hook_Weapon.orig_setCycleLossCD orig, Weapon self)
    {
        if (_enabled && IsShieldWeapon(self))
        {
            UnlockShieldWeapon(self, "weapon.setCycleLossCD.skipped");
            return;
        }

        orig(self);
    }

    private static bool HookWeaponHasCycleLossCd(Hook_Weapon.orig_hasCycleLossCD orig, Weapon self)
    {
        if (_enabled && IsShieldWeapon(self))
        {
            UnlockShieldWeapon(self, "weapon.hasCycleLossCD.false");
            return false;
        }

        return orig(self);
    }

    private static bool IsShieldWeapon(Weapon? weapon)
    {
        if (weapon == null) return false;

        try
        {
            return weapon.isShield();
        }
        catch
        {
            return false;
        }
    }

    private static void UnlockShieldWeapon(Weapon? weapon, string reason)
    {
        if (!IsShieldWeapon(weapon)) return;

        try
        {
            weapon!.needButtonRelease = false;
            weapon.requireRelease = false;

            try
            {
                weapon.cd?.cdList?.resize(0);
            }
            catch
            {
            }

            UnlockShieldState(weapon.asShield(), reason);
        }
        catch (Exception ex)
        {
            DebugLog($"UnlockShieldWeapon failed: reason={reason}, {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void UnlockShieldState(BaseShield? shield, string reason)
    {
        if (shield == null) return;

        // 原版用这个标记限制同一轮盾牌动作只触发一次弹反；通用执行层放行时顺手清掉。
        shield.parriedSomething = false;
        shield.needButtonRelease = false;
        shield.requireRelease = false;

        try
        {
            shield.cd?.cdList?.resize(0);
        }
        catch (Exception ex)
        {
            DebugLog($"Shield cdList clear failed: {ex.GetType().Name}: {ex.Message}");
        }

        DebugLog($"Shield state unlocked: reason={reason}, item={SafeToString(shield.item)}");
    }

    private static void ReloadConfigIfChanged(bool force)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_configPath)) return;

            if (!IOFile.Exists(_configPath))
            {
                SaveConfig();
                _configLastWriteTimeUtc = IOFile.GetLastWriteTimeUtc(_configPath);
                DebugLog("Config not found; created default config.");
                return;
            }

            var lastWriteTimeUtc = IOFile.GetLastWriteTimeUtc(_configPath);
            if (!force && lastWriteTimeUtc == _configLastWriteTimeUtc) return;

            var json = IOFile.ReadAllText(_configPath);
            var config = JsonSerializer.Deserialize<InfiniteShieldParryConfig>(json);
            if (config == null)
            {
                DebugLog("Config reload skipped: deserialized config is null.");
                return;
            }

            _enabled = config.Enabled;
            _configLastWriteTimeUtc = lastWriteTimeUtc;
            DebugLog($"Config loaded: Enabled={_enabled}");
        }
        catch (Exception ex)
        {
            DebugLog($"Config reload failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void SaveConfig()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_configPath)) return;

            Directory.CreateDirectory(IOPath.GetDirectoryName(_configPath)!);

            var config = new InfiniteShieldParryConfig
            {
                Enabled = _enabled,
            };

            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
            {
                WriteIndented = true,
            });

            IOFile.WriteAllText(_configPath, json);
            _configLastWriteTimeUtc = IOFile.GetLastWriteTimeUtc(_configPath);
            DebugLog($"Config saved: Enabled={_enabled}");
        }
        catch (Exception ex)
        {
            DebugLog($"Config save failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string Localize(string zh, string en)
    {
        return IsChineseLanguage() ? zh : en;
    }

    private static bool IsChineseLanguage()
    {
        try
        {
            var culture = CultureInfo.CurrentUICulture.Name;
            return culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    internal static string SafeToString(object? value)
    {
        try
        {
            return value?.ToString() ?? "null";
        }
        catch
        {
            return "unknown";
        }
    }

    internal static void DebugLog(string message)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_debugLogPath)) return;

            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";
            IOFile.AppendAllText(_debugLogPath, line);
        }
        catch
        {
        }
    }
}

internal sealed class InfiniteShieldParryConfig
{
    public bool Enabled { get; set; } = true;
}

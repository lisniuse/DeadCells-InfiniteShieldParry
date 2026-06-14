# InfiniteShieldParry

`[DCCM] 无限盾反 / Infinite Shield Parry`

Dead Cells Core Modding / DCCM mod. It removes the waiting time after a successful shield parry, so shield parries can be chained rapidly.

Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3744358430

## 功能

- 使用盾牌成功弹反后，立刻重置该盾牌的冷却。
- 清理盾牌内部“已经弹反过一次”的标记，允许连续抖刀。
- 支持中文和英文设置菜单。
- 支持 `config.json` 热加载启用或关闭。

## Features

- Resets shield cooldown immediately after a successful shield parry.
- Clears the shield's internal one-parry marker so rapid chained parries are possible.
- Chinese and English settings menu.
- `config.json` hot reload for enabling or disabling the mod.

## Config

```json
{
  "Enabled": true
}
```

## Build

From the Dead Cells install/workspace root:

```powershell
$env:DCCM_MDK_ROOT = (Resolve-Path .\dev\core\mdk\bin).Path
$env:DCCM_ROOT = (Resolve-Path .\coremod).Path + "\"
dotnet build .\dev\InfiniteShieldParry\InfiniteShieldParry.csproj -v:minimal
```

The project is configured with `AutoInstallMod=true`.

## License

MIT

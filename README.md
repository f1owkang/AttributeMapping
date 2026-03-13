# AttributeMapping

用于 GstarCAD（2021） 的 .NET 插件示例：
- 通过 `INI` 配置自定义命令别名
- 按映射规则批量修改块属性键（`Tag`）
- 支持注册表方式加载/卸载插件

## 1. 环境要求

- .NET Framework `4.8`
- C# `7.3`
- GstarCAD `2021`（注册表路径按 `R21\zh-CN`）
- 已正确引用 GRX/.NET SDK（`GrxCAD.*`）

## 2. 主要文件

- `MappingExtension.cs`：插件入口、命令与属性键映射逻辑
- `IniFileHelper.cs`：INI 读写工具
- `config.ini`：命令与属性映射配置
- `load-AttributeMapping.reg`：注册插件
- `unload-AttributeMapping.reg`：卸载插件注册

## 3. 命令说明

- `map`：执行属性键映射（选择块参照后生效）
- `reconfig`：重载 `config.ini`

> 说明：`map` 会先读取块定义中的原始属性键，再按配置映射修改，并同步更新该块定义对应的块参照属性键。

## 4. 配置文件（config.ini）

```ini
[Commands]
MapCommand=MAP
MapAliases=MYMAP

[AttributeMapping]
OLD_TAG=NEW_TAG
NAME=名称
DESC=描述
```

- `MapCommand`：主命令名（配置展示用）
- `MapAliases`：命令别名，支持 `, ; | 空格` 分隔
- `[AttributeMapping]`：键名映射，格式 `原键=新键`

## 5. 使用步骤

1. 编译生成 `AttributeMapping.dll`
2. 将 `dll` 与 `config.ini` 放在同一目录
3. 任选一种加载方式：
   - 手动 `NETLOAD`
   - 导入 `load-AttributeMapping.reg` 自动加载
4. 在 CAD 中执行：
   - `reconfig`（可选，修改配置后建议执行）
   - `map`
   - 选择目标块参照

## 6. 注册表加载（2021）

注册路径：

`HKEY_CURRENT_USER\SOFTWARE\Gstarsoft\GstarCAD\R21\zh-CN\Applications\AttributeMapping`

关键值：
- `MANAGED` = `1`
- `Loader` = `你的 DLL 全路径`

可直接使用：
- `load-AttributeMapping.reg`
- `unload-AttributeMapping.reg`

## 7. 注意事项

- 若目标新键已存在，程序会跳过冲突并输出提示。
- 建议先备份图纸再批量修改属性键。
- 修改 `config.ini` 后请执行 `reconfig` 使配置生效。

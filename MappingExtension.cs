using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using GrxCAD.ApplicationServices;
using GrxCAD.DatabaseServices;
using GrxCAD.EditorInput;
using GrxCAD.Runtime;

[assembly: ExtensionApplication(typeof(AttributeMapping.MappingExtension))]
[assembly: CommandClass(typeof(AttributeMapping.MappingExtension))]

namespace AttributeMapping
{
    /// <summary>
    /// AttributeMapping 插件入口，负责命令初始化、配置加载与键名映射。
    /// </summary>
    public class MappingExtension : IExtensionApplication
    {
        /// <summary>
        /// INI 配置访问器。
        /// </summary>
        private static IniFileHelper _config;

        /// <summary>
        /// 属性键名映射表（原键名 -> 目标键名）。
        /// </summary>
        private static Dictionary<string, string> _attributeMapping;

        /// <summary>
        /// 可用命令别名集合（忽略大小写）。
        /// </summary>
        private static HashSet<string> _commandAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 配置文件完整路径。
        /// </summary>
        private static string _configPath;

        /// <summary>
        /// 是否已挂接未知命令事件。
        /// </summary>
        private static bool _unknownCommandHooked;

        /// <summary>
        /// 未知命令事件委托实例。
        /// </summary>
        private static Delegate _unknownCommandDelegate;

        /// <summary>
        /// 静态构造：确定配置路径并预加载配置。
        /// </summary>
        static MappingExtension()
        {
            string assemblyPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            _configPath = Path.Combine(Path.GetDirectoryName(assemblyPath), "config.ini");
            EnsureConfigLoaded();
        }

        /// <summary>
        /// 插件初始化入口。
        /// </summary>
        public void Initialize()
        {
            EnsureConfigLoaded();
            TryHookUnknownCommand();
        }

        /// <summary>
        /// 插件卸载入口。
        /// </summary>
        public void Terminate()
        {
        }

        /// <summary>
        /// 确保配置文件存在并加载到内存。
        /// </summary>
        private static void EnsureConfigLoaded()
        {
            if (!File.Exists(_configPath))
            {
                CreateDefaultConfig(_configPath);
            }

            _config = new IniFileHelper(_configPath);
            _attributeMapping = _config.GetSection("AttributeMapping");
            LoadCommandAliases();
        }

        /// <summary>
        /// 从配置读取主命令和别名。
        /// </summary>
        private static void LoadCommandAliases()
        {
            _commandAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _commandAliases.Add("MAP");

            AddAlias(_config.GetValue("Commands", "MapCommand", "MAP"));

            string aliasLine = _config.GetValue("Commands", "MapAliases", string.Empty);
            if (!string.IsNullOrWhiteSpace(aliasLine))
            {
                string[] parts = aliasLine.Split(new[] { ',', ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string part in parts)
                {
                    AddAlias(part);
                }
            }
        }

        /// <summary>
        /// 添加命令别名（自动去除空白与重复）。
        /// </summary>
        /// <param name="alias">要添加的别名。</param>
        private static void AddAlias(string alias)
        {
            if (!string.IsNullOrWhiteSpace(alias))
            {
                _commandAliases.Add(alias.Trim());
            }
        }

        /// <summary>
        /// 尝试挂接未知命令事件，用于拦截自定义别名。
        /// </summary>
        private static void TryHookUnknownCommand()
        {
            if (_unknownCommandHooked)
            {
                return;
            }

            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                return;
            }

            var eventInfo = doc.GetType().GetEvent("UnknownCommand");
            if (eventInfo == null)
            {
                return;
            }

            _unknownCommandDelegate = BuildUnknownCommandDelegate(eventInfo.EventHandlerType);
            if (_unknownCommandDelegate == null)
            {
                return;
            }

            eventInfo.AddEventHandler(doc, _unknownCommandDelegate);
            _unknownCommandHooked = true;
        }

        /// <summary>
        /// 根据运行时事件签名创建兼容的委托。
        /// </summary>
        /// <param name="handlerType">事件处理器类型。</param>
        /// <returns>可绑定的事件委托；若不匹配则返回 null。</returns>
        private static Delegate BuildUnknownCommandDelegate(Type handlerType)
        {
            var invoke = handlerType.GetMethod("Invoke");
            if (invoke == null)
            {
                return null;
            }

            var parameters = invoke.GetParameters();
            if (parameters.Length != 2)
            {
                return null;
            }

            var senderParam = Expression.Parameter(parameters[0].ParameterType, "sender");
            var argsParam = Expression.Parameter(parameters[1].ParameterType, "args");

            var body = Expression.Call(
                typeof(MappingExtension).GetMethod("HandleUnknownCommand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static),
                Expression.Convert(senderParam, typeof(object)),
                Expression.Convert(argsParam, typeof(object)));

            return Expression.Lambda(handlerType, body, senderParam, argsParam).Compile();
        }

        /// <summary>
        /// 处理未知命令事件：若命中别名则执行 MAP 主逻辑。
        /// </summary>
        /// <param name="sender">事件发送者（通常是文档对象）。</param>
        /// <param name="args">事件参数对象。</param>
        private static void HandleUnknownCommand(object sender, object args)
        {
            string inputCommand = GetUnknownCommandName(args);
            if (string.IsNullOrWhiteSpace(inputCommand))
            {
                return;
            }

            if (!_commandAliases.Contains(inputCommand))
            {
                return;
            }

            var doc = sender as Document;
            ExecuteMap(doc);
            TryMarkHandled(args);
        }

        /// <summary>
        /// 从未知命令事件参数中提取命令名。
        /// </summary>
        /// <param name="args">事件参数对象。</param>
        /// <returns>命令名；不存在时返回空字符串。</returns>
        private static string GetUnknownCommandName(object args)
        {
            if (args == null)
            {
                return string.Empty;
            }

            string[] names = { "GlobalCommandName", "CommandName", "Name" };
            var type = args.GetType();

            foreach (string propName in names)
            {
                var prop = type.GetProperty(propName);
                if (prop == null)
                {
                    continue;
                }

                var value = prop.GetValue(args, null) as string;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// 尝试将未知命令事件标记为已处理。
        /// </summary>
        /// <param name="args">事件参数对象。</param>
        private static void TryMarkHandled(object args)
        {
            if (args == null)
            {
                return;
            }

            var handledProp = args.GetType().GetProperty("Handled");
            if (handledProp != null && handledProp.PropertyType == typeof(bool) && handledProp.CanWrite)
            {
                handledProp.SetValue(args, true, null);
            }
        }

        /// <summary>
        /// 创建默认配置文件模板。
        /// </summary>
        /// <param name="configPath">配置文件完整路径。</param>
        private static void CreateDefaultConfig(string configPath)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; AttributeMapping 配置文件");
            sb.AppendLine("; 用于自定义命令和属性键值映射");
            sb.AppendLine();
            sb.AppendLine("[Commands]");
            sb.AppendLine("; 自定义命令名称");
            sb.AppendLine("MapCommand=MAP");
            sb.AppendLine("; 多个别名用英文逗号分隔，例如：MYMAP,AMAP");
            sb.AppendLine("MapAliases=MYMAP");
            sb.AppendLine();
            sb.AppendLine("[AttributeMapping]");
            sb.AppendLine("; 键值对映射：原始键名=目标键名");
            sb.AppendLine("; 例如：将属性编辑器中的\"Name\"映射为\"名称\"");
            sb.AppendLine("; Name=名称");
            sb.AppendLine("; Description=描述");
            sb.AppendLine("; Type=类型");
            sb.AppendLine("; Value=值");
            sb.AppendLine();

            File.WriteAllText(configPath, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>
        /// 固定入口命令（内核命令名）。
        /// </summary>
        [CommandMethod("map")]
        public void Map()
        {
            ExecuteMap(Application.DocumentManager.MdiActiveDocument);
        }

        /// <summary>
        /// 执行 MAP 主逻辑并输出当前配置状态。
        /// </summary>
        /// <param name="doc">当前文档对象。</param>
        private static void ExecuteMap(Document doc)
        {
            if (doc == null)
            {
                doc = Application.DocumentManager.MdiActiveDocument;
            }

            if (doc == null)
            {
                return;
            }

            if (_attributeMapping == null || _attributeMapping.Count == 0)
            {
                doc.Editor.WriteMessage("\n未配置属性映射，请先在 config.ini 的 [AttributeMapping] 节添加映射规则。");
                return;
            }

            PromptEntityOptions options = new PromptEntityOptions("\n请选择要处理的块参照: ");
            options.SetRejectMessage("\n选择对象不是块参照。");
            options.AddAllowedClass(typeof(BlockReference), true);

            PromptEntityResult result = doc.Editor.GetEntity(options);
            if (result.Status != PromptStatus.OK)
            {
                return;
            }

            int defChangedCount = 0;
            int refChangedCount = 0;
            string blockName = string.Empty;

            using (doc.LockDocument())
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                BlockReference selectedRef = tr.GetObject(result.ObjectId, OpenMode.ForRead) as BlockReference;
                if (selectedRef == null)
                {
                    doc.Editor.WriteMessage("\n未能读取块参照。");
                    return;
                }

                ObjectId targetBlockDefId = selectedRef.IsDynamicBlock ? selectedRef.DynamicBlockTableRecord : selectedRef.BlockTableRecord;
                BlockTableRecord targetBlockDef = tr.GetObject(targetBlockDefId, OpenMode.ForWrite) as BlockTableRecord;
                if (targetBlockDef == null)
                {
                    doc.Editor.WriteMessage("\n未能读取块定义。");
                    return;
                }

                blockName = targetBlockDef.Name;

                Dictionary<string, string> tagChanges = ApplyMappingToBlockDefinition(targetBlockDef, tr, ref defChangedCount, doc.Editor);
                if (tagChanges.Count > 0)
                {
                    refChangedCount = ApplyMappingToBlockReferences(doc.Database, targetBlockDefId, tagChanges, tr);
                }

                tr.Commit();
            }

            string commandName = _config.GetValue("Commands", "MapCommand", "MAP");
            doc.Editor.WriteMessage("\n命令: " + commandName);
            doc.Editor.WriteMessage("\n块名: " + blockName);
            doc.Editor.WriteMessage("\n块定义中修改键数量: " + defChangedCount);
            doc.Editor.WriteMessage("\n块参照中修改键数量: " + refChangedCount);
        }

        /// <summary>
        /// 在块定义中按映射规则修改 AttributeDefinition 的 Tag。
        /// </summary>
        /// <param name="blockDef">目标块定义。</param>
        /// <param name="tr">当前事务。</param>
        /// <param name="changedCount">实际修改数量输出。</param>
        /// <param name="editor">编辑器输出对象。</param>
        /// <returns>实际生效的键修改映射（旧键 -> 新键）。</returns>
        private static Dictionary<string, string> ApplyMappingToBlockDefinition(BlockTableRecord blockDef, Transaction tr, ref int changedCount, Editor editor)
        {
            Dictionary<string, string> plannedChanges = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> existedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (ObjectId id in blockDef)
            {
                AttributeDefinition ad = tr.GetObject(id, OpenMode.ForRead) as AttributeDefinition;
                if (ad == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(ad.Tag))
                {
                    existedTags.Add(ad.Tag);
                }
            }

            foreach (ObjectId id in blockDef)
            {
                AttributeDefinition ad = tr.GetObject(id, OpenMode.ForRead) as AttributeDefinition;
                if (ad == null || string.IsNullOrWhiteSpace(ad.Tag))
                {
                    continue;
                }

                string oldTag = ad.Tag;
                string newTag = MapAttributeKey(oldTag);
                if (string.IsNullOrWhiteSpace(newTag) || string.Equals(oldTag, newTag, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (existedTags.Contains(newTag) && !plannedChanges.ContainsKey(oldTag))
                {
                    editor.WriteMessage("\n跳过冲突键: " + oldTag + " -> " + newTag + "（目标键已存在）");
                    continue;
                }

                ad.UpgradeOpen();
                ad.Tag = newTag;

                existedTags.Remove(oldTag);
                existedTags.Add(newTag);
                plannedChanges[oldTag] = newTag;
                changedCount++;
            }

            return plannedChanges;
        }

        /// <summary>
        /// 将块定义中的键修改同步到数据库中该定义对应的所有块参照。
        /// </summary>
        /// <param name="db">当前数据库。</param>
        /// <param name="targetBlockDefId">目标块定义 Id。</param>
        /// <param name="tagChanges">键修改映射（旧键 -> 新键）。</param>
        /// <param name="tr">当前事务。</param>
        /// <returns>修改的 AttributeReference 键数量。</returns>
        private static int ApplyMappingToBlockReferences(Database db, ObjectId targetBlockDefId, Dictionary<string, string> tagChanges, Transaction tr)
        {
            int changedCount = 0;

            BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
            if (bt == null)
            {
                return changedCount;
            }

            foreach (ObjectId btrId in bt)
            {
                BlockTableRecord container = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                if (container == null)
                {
                    continue;
                }

                foreach (ObjectId entId in container)
                {
                    BlockReference br = tr.GetObject(entId, OpenMode.ForRead) as BlockReference;
                    if (br == null)
                    {
                        continue;
                    }

                    ObjectId refDefId = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                    if (refDefId != targetBlockDefId)
                    {
                        continue;
                    }

                    foreach (ObjectId attId in br.AttributeCollection)
                    {
                        AttributeReference ar = tr.GetObject(attId, OpenMode.ForWrite) as AttributeReference;
                        if (ar == null || string.IsNullOrWhiteSpace(ar.Tag))
                        {
                            continue;
                        }

                        string mappedTag;
                        if (!tagChanges.TryGetValue(ar.Tag, out mappedTag))
                        {
                            continue;
                        }

                        ar.Tag = mappedTag;
                        changedCount++;
                    }
                }
            }

            return changedCount;
        }

        /// <summary>
        /// 根据配置映射属性键名。
        /// </summary>
        /// <param name="originalKey">原始键名。</param>
        /// <returns>映射后的键名；未配置则返回原始键名。</returns>
        public static string MapAttributeKey(string originalKey)
        {
            if (_attributeMapping.ContainsKey(originalKey))
            {
                return _attributeMapping[originalKey];
            }

            return originalKey;
        }

        /// <summary>
        /// 获取全部属性映射（副本）。
        /// </summary>
        /// <returns>属性映射字典副本。</returns>
        public static Dictionary<string, string> GetAttributeMappings()
        {
            return new Dictionary<string, string>(_attributeMapping);
        }

        /// <summary>
        /// 重新加载配置并刷新命令别名。
        /// </summary>
        [CommandMethod("reconfig")]
        public void ReloadConfig()
        {
            EnsureConfigLoaded();
            TryHookUnknownCommand();

            Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage("\n配置文件已重新加载");
        }
    }
}

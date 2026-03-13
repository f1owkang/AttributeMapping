using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AttributeMapping
{
    /// <summary>
    /// 简单 INI 文件读写工具，支持 Section/Key=Value 结构。
    /// </summary>
    public class IniFileHelper
    {
        /// <summary>
        /// INI 内存数据缓存。
        /// </summary>
        private Dictionary<string, Dictionary<string, string>> _data;

        /// <summary>
        /// INI 文件路径。
        /// </summary>
        private string _filePath;

        /// <summary>
        /// 初始化 INI 工具并加载文件内容。
        /// </summary>
        /// <param name="filePath">INI 文件完整路径。</param>
        public IniFileHelper(string filePath)
        {
            _filePath = filePath;
            _data = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Load();
        }

        /// <summary>
        /// 从磁盘读取并解析 INI 数据。
        /// </summary>
        private void Load()
        {
            if (!File.Exists(_filePath))
            {
                return;
            }

            string currentSection = "";
            foreach (string line in File.ReadAllLines(_filePath, Encoding.UTF8))
            {
                string trimmedLine = line.Trim();

                if (string.IsNullOrWhiteSpace(trimmedLine) || trimmedLine.StartsWith(";") || trimmedLine.StartsWith("#"))
                {
                    continue;
                }

                if (trimmedLine.StartsWith("[") && trimmedLine.EndsWith("]"))
                {
                    currentSection = trimmedLine.Substring(1, trimmedLine.Length - 2).Trim();
                    if (!_data.ContainsKey(currentSection))
                    {
                        _data[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }
                    continue;
                }

                int equalIndex = trimmedLine.IndexOf('=');
                if (equalIndex > 0)
                {
                    string key = trimmedLine.Substring(0, equalIndex).Trim();
                    string value = trimmedLine.Substring(equalIndex + 1).Trim();

                    if (!string.IsNullOrEmpty(currentSection))
                    {
                        _data[currentSection][key] = value;
                    }
                }
            }
        }

        /// <summary>
        /// 读取指定节下的键值。
        /// </summary>
        /// <param name="section">节名称。</param>
        /// <param name="key">键名称。</param>
        /// <param name="defaultValue">默认值。</param>
        /// <returns>存在时返回配置值，否则返回默认值。</returns>
        public string GetValue(string section, string key, string defaultValue = "")
        {
            if (_data.ContainsKey(section) && _data[section].ContainsKey(key))
            {
                return _data[section][key];
            }
            return defaultValue;
        }

        /// <summary>
        /// 获取指定节的全部键值（副本）。
        /// </summary>
        /// <param name="section">节名称。</param>
        /// <returns>键值字典副本，不存在时返回空字典。</returns>
        public Dictionary<string, string> GetSection(string section)
        {
            if (_data.ContainsKey(section))
            {
                return new Dictionary<string, string>(_data[section], StringComparer.OrdinalIgnoreCase);
            }
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 判断节是否存在。
        /// </summary>
        /// <param name="section">节名称。</param>
        /// <returns>存在返回 true，否则 false。</returns>
        public bool SectionExists(string section)
        {
            return _data.ContainsKey(section);
        }

        /// <summary>
        /// 设置指定节键值（不存在时自动创建节）。
        /// </summary>
        /// <param name="section">节名称。</param>
        /// <param name="key">键名称。</param>
        /// <param name="value">键值内容。</param>
        public void SetValue(string section, string key, string value)
        {
            if (!_data.ContainsKey(section))
            {
                _data[section] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            _data[section][key] = value;
        }

        /// <summary>
        /// 将内存中的 INI 数据写回磁盘。
        /// </summary>
        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            foreach (var section in _data)
            {
                sb.AppendLine($"[{section.Key}]");
                foreach (var kvp in section.Value)
                {
                    sb.AppendLine($"{kvp.Key}={kvp.Value}");
                }
                sb.AppendLine();
            }

            File.WriteAllText(_filePath, sb.ToString(), Encoding.UTF8);
        }
    }
}

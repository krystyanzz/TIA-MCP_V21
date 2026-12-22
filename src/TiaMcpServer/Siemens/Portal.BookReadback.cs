using Siemens.Engineering;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HmiUnified.UI.Controls;
using Siemens.Engineering.SW;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private object ReadBookState(PlcSoftware plc, HmiSoftware hmi, List<EngineeringRow> rows)
        {
            var group = plc.TagTableGroup;
            var plcTags = Tags(group.TagTables, group.Groups).ToLookup(t => t.Name);
            var records = new List<object>();
            foreach (var r in rows)
            {
                object? value = null;
                string key = r.Identifier(0);
                switch (r.Sheet)
                {
                    case "TagsPLC":
                        var p = plcTags[key].SingleOrDefault();
                        if (p != null) value = new { p.Name, p.LogicalAddress, p.DataTypeName };
                        break;
                    case "TagsHMI":
                        var t = hmi.Tags.Find(key);
                        if (t != null) value = new { t.Name, t.HmiDataType, t.Connection, t.PlcTag };
                        break;
                    case "Alarmes":
                        var digital = hmi.DiscreteAlarms.Find(key);
                        var analog = hmi.AnalogAlarms.Find(key);
                        if (digital != null) value = new { digital.Id, digital.Name, digital.RaisedStateTag, digital.AlarmClass,
                            digital.RaisedStateTagBitNumber, text = digital.EventText.Items.Select(i => i.Text).ToArray() };
                        if (analog != null) value = new { analog.Id, analog.Name, analog.RaisedStateTag, analog.AlarmClass,
                            condition = analog.Condition.ToString(), analog.ConditionValue, text = analog.EventText.Items.Select(i => i.Text).ToArray() };
                        break;
                    case "Tendencias":
                        string tag = r.Identifier(2), log = r.Identifier(1);
                        var history = hmi.DataLogs.Find(log);
                        var sample = hmi.Tags.Find(tag)?.LoggingTags.Find(log + "_" + tag);
                        var chart = hmi.Screens.Find(key)?.ScreenItems.Find("ProcessTrend") as HmiTrendControl;
                        var area = chart?.TrendAreas.SingleOrDefault(a => a.Trends.Any(c => c.DataSourceY.Source == tag + ":" + log + "_" + tag));
                        var axis = area?.LeftValueAxes.FirstOrDefault();
                        var curve = area?.Trends.FirstOrDefault(c => c.DataSourceY.Source == tag + ":" + log + "_" + tag);
                        if (history != null || chart != null || sample != null)
                            value = new { log, media = history?.Settings.StorageDevice.ToString(), days = history?.Settings.LogTimePeriod.Days,
                                cycle = sample?.Cycle, archive = sample?.DataLog, source = curve?.DataSourceY.Source, min = axis?.BeginValue,
                                max = axis?.EndValue, label = curve?.DisplayName.Items.Select(i => i.Text).ToArray() };
                        break;
                    default:
                        var block = plc.BlockGroup.Blocks.Find(key);
                        if (block != null) value = new { block.Name, block.Number, block.IsConsistent, language = block.ProgrammingLanguage.ToString() };
                        break;
                }
                records.Add(new { r.Sheet, r.Row, key, value, found = value != null });
            }
            var runtime = (IEngineeringObject)hmi.RuntimeSettings;
            var loggingSettings = runtime.GetAttributeInfos().Where(a =>
                new[] { "Logging", "Archive", "Storage", "Database" }.Any(token => a.Name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(a => new { a.Name, access = a.AccessMode.ToString(), value = TryAttribute(runtime, a.Name)?.ToString() }).ToArray();
            return new { projectPath = CurrentProjectPath, records, loggingSettings, changed = false };
        }
    }
}

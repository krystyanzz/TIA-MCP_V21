using Siemens.Engineering;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HmiUnified.HmiAlarm.HmiAlarmCommon;
using Siemens.Engineering.HmiUnified.LoggingTags;
using Siemens.Engineering.HmiUnified.HmiLogging.HmiLoggingCommon;
using Siemens.Engineering.HmiUnified.UI.Controls;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Xml.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private static void SetBookText(MultilingualText field, string value)
        {
            var items = field.Items.ToList();
            if (!items.Any()) throw new InvalidOperationException("No active language.");
            foreach (var item in items)
            {
                item.Text = new XElement("body", new XElement("p", value)).ToString(SaveOptions.DisableFormatting);
                if (XElement.Parse(item.Text).Value != value) throw new InvalidOperationException("Text readback mismatch.");
            }
        }

        private static void PrepareAlarm(HmiSoftware hmi, EngineeringRow r, Dictionary<string, string> tags,
            List<Action> actions, List<object> details, bool validateOnly)
        {
            string name = r.Identifier(0), tag = r.Identifier(1);
            if (!tags.TryGetValue(tag, out var type)) throw r.Error("Unknown HMI tag " + tag);
            bool discrete = r[2] == "Digital";
            if (discrete ? type != "Bool" || r[3] != "" : (r[2] != "Alto" && r[2] != "Baixo") || type != "Real")
                throw r.Error("Digital requires Bool and blank limit. Alto/Baixo require Real.");
            double threshold = discrete ? 0 : r.Number(3);
            if (r[5].Length == 0 || r[5].Contains("\n")) throw r.Error("Expected single-line alarm text.");
            if (r[6] != "" && r.Number(6) != 0) throw r.Error("Hysteresis is not exposed by this V21 alarm API.");
            if (!hmi.AlarmClasses.Any(c => c.Name == r[4]))
                throw r.Error("Select an existing class: " + string.Join(", ", hmi.AlarmClasses.Select(c => c.Name)));
            if (validateOnly) return;
            if (hmi.DiscreteAlarms.Find(name) != null || hmi.AnalogAlarms.Find(name) != null)
                throw r.Error("Alarm already exists: " + name);
            var condition = r[2] == "Alto" ? HmiAlarmCondition.UpperLimit : HmiAlarmCondition.LowerLimit;
            actions.Add(() =>
            {
                if (discrete)
                {
                    var alarm = hmi.DiscreteAlarms.Create(name);
                    alarm.AlarmClass = r[4];
                    alarm.RaisedStateTag = tag;
                    alarm.RaisedStateTagBitNumber = 0;
                    SetBookText(alarm.EventText, r[5]);
                    var read = hmi.DiscreteAlarms.Find(name);
                    if (read == null || read.AlarmClass != r[4] || read.RaisedStateTag != tag || read.RaisedStateTagBitNumber != 0)
                        throw r.Error("Discrete alarm verification failed.");
                    details.Add(new { read.Name, read.Id, read.RaisedStateTag, read.AlarmClass });
                }
                else
                {
                    var alarm = hmi.AnalogAlarms.Create(name);
                    alarm.AlarmClass = r[4];
                    alarm.RaisedStateTag = tag;
                    alarm.Condition = condition;
                    alarm.ConditionValue = threshold;
                    SetBookText(alarm.EventText, r[5]);
                    var read = hmi.AnalogAlarms.Find(name);
                    if (read == null || read.AlarmClass != r[4] || read.RaisedStateTag != tag ||
                        read.Condition != condition || Convert.ToSingle(read.ConditionValue) != (float)threshold)
                        throw r.Error("Analog alarm verification failed.");
                    details.Add(new { read.Name, read.Id, read.RaisedStateTag, read.AlarmClass, read.ConditionValue });
                }
            });
        }

        private static void PrepareTrend(HmiSoftware hmi, EngineeringRow[] rows, Dictionary<string, string> tags,
            List<Action> actions, List<object> details, string? storageDevice, bool validateOnly)
        {
            var first = rows[0];
            string screen = first.Identifier(0), log = first.Identifier(1);
            uint days = first.Integer(4, 365);
            DeviceNode? media = null;
            if (storageDevice != null)
            {
                if (!new[] { "Local", "Default", "SDX51", "USBX61", "USBX62" }.Contains(storageDevice))
                    throw first.Error("Unsupported storage device.");
                media = (DeviceNode)Enum.Parse(typeof(DeviceNode), storageDevice);
            }
            var prior = hmi.DataLogs.Find(log);
            var existing = hmi.Screens.Find(screen)?.ScreenItems.Find("ProcessTrend") as HmiTrendControl;
            if (prior != null && media.HasValue && existing != null)
            {
                if (existing.TrendAreas.Count != rows.Length || prior.Settings.LogTimePeriod.Days != days)
                    throw first.Error("Trend configuration differs. Storage-only change refused.");
                foreach (var row in rows)
                {
                    var tag = row.Identifier(2);
                    var id = log + "_" + tag;
                    var sample = hmi.Tags.Find(tag)?.LoggingTags.Find(id);
                    if (row[1] != log || sample?.DataLog != log ||
                        !existing.TrendAreas.Any(area => area.Trends.Any(c => c.DataSourceY.Source == tag + ":" + id)))
                        throw row.Error("No matching series for the requested medium change.");
                }
                var original = prior.Settings.StorageDevice;
                details.Add(new { log, current = original.ToString(), requested = storageDevice });
                if (original != media.Value) actions.Add(() =>
                {
                    if (prior.Settings.StorageDevice != original) throw first.Error("Storage changed.");
                    prior.Settings.StorageDevice = media.Value;
                    if (prior.Settings.StorageDevice != media.Value) throw first.Error("Storage change rejected.");
                });
                return;
            }
            if (rows.Length > 4 || (!validateOnly && (hmi.Screens.Find(screen) != null || prior != null)))
                throw first.Error("Existing screen/log or more than four trend areas.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                string tag = r.Identifier(2);
                if (r[0] != screen || r[1] != log || r[4] != first[4] || r[3] == "" || r[7] == "" || r.Number(5) >= r.Number(6))
                    throw r.Error("Check screen, log, cycle, retention, limits and unit.");
                if (!tags.TryGetValue(tag, out var type) || type == "Bool" || !names.Add(tag))
                    throw r.Error("Expected a distinct numeric HMI tag.");
                if (!validateOnly && hmi.Tags.Find(tag)?.LoggingTags.Find(log + "_" + tag) != null)
                    throw r.Error("Logging tag already exists.");
            }
            if (validateOnly) return;
            actions.Add(() =>
            {
                var archive = hmi.DataLogs.Create(log);
                if (media.HasValue) archive.Settings.StorageDevice = media.Value;
                archive.Settings.LogTimePeriod.Days = days;
                if (archive.Settings.LogTimePeriod.Days != days) throw first.Error("Retention mismatch.");
                var page = hmi.Screens.Create(screen);
                page.Width = 800;
                page.Height = 480;
                var chart = page.ScreenItems.Create<HmiTrendControl>("ProcessTrend");
                chart.Left = 8;
                chart.Top = 8;
                chart.Width = 784;
                chart.Height = 464;
                int i = 0;
                foreach (var r in rows)
                {
                    var tag = hmi.Tags.Find(r[2]) ?? throw r.Error("Tag missing.");
                    string id = log + "_" + r[2];
                    var sample = tag.LoggingTags.Create(id);
                    sample.DataLog = log;
                    sample.LoggingMode = HmiLoggingMode.Cyclic;
                    var cycle = r[3] == "1 s" ? "T1s" : r[3];
                    if (sample.Cycle != cycle) sample.Cycle = cycle;
                    var area = chart.TrendAreas.Count > i ? chart.TrendAreas[i] : chart.TrendAreas.Create("Area" + i);
                    var axis = area.LeftValueAxes.Count > 0 ? area.LeftValueAxes[0] : area.LeftValueAxes.Create("Scale" + i);
                    axis.AutoRange = false;
                    axis.BeginValue = r.Number(5);
                    axis.EndValue = r.Number(6);
                    var curve = area.Trends.Count > 0 ? area.Trends[0] : area.Trends.Create();
                    curve.LineColor = i++ % 2 == 0 ? Color.Teal : Color.DarkOrange;
                    curve.DataSourceY.Source = r[2] + ":" + id;
                    SetBookText(curve.DisplayName, r[2] + " (" + r[7] + ")");
                    if (sample.DataLog != log || sample.LoggingMode != HmiLoggingMode.Cyclic || sample.Cycle != cycle ||
                        curve.DataSourceY.Source != r[2] + ":" + id || axis.BeginValue != r.Number(5) || axis.EndValue != r.Number(6))
                        throw r.Error("Logging or trend readback mismatch.");
                    details.Add(new { sample.Name, sample.Cycle, sample.DataLog, curve.DataSourceY.Source,
                        axis.BeginValue, axis.EndValue, days });
                }
            });
        }
    }
}

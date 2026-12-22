using Siemens.Engineering.HmiUnified;
using System;
using System.Collections.Generic;
using System.Linq;
using TiaMcpServer.Models.Unified;
using TiaMcpServer.Siemens.Unified;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        public object CreateStatusScreen(IUnifiedShapeService shapes, string expectedProjectPath,
            string hmiDeviceName, string screenName, string[] tagNames, bool apply)
        {
            RequireHardwareProject(expectedProjectPath);
            if (string.IsNullOrWhiteSpace(screenName) || tagNames == null || tagNames.Length < 1 || tagNames.Length > 8 ||
                tagNames.Any(string.IsNullOrWhiteSpace) || tagNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != tagNames.Length)
                throw new ArgumentException("Supply a new screen name and one to eight distinct Boolean tags.");
            var hmi = GetUnifiedSoftware(hmiDeviceName) as HmiSoftware ?? throw new ArgumentException("Unified panel not found.");
            if (hmi.Screens.Find(screenName) != null) throw new InvalidOperationException("Screen already exists.");
            var tags = shapes.ListTags(hmiDeviceName).ToLookup(t => t.Name, StringComparer.Ordinal);
            var items = new List<UnifiedShapeSpec>();
            var bindings = new List<UnifiedDynamizationSpec>();
            void Label(string key, int y, string text, string color) => items.Add(new UnifiedShapeSpec
                { Type = "Text", Name = key, Left = 32, Top = y, Width = 590, Height = 32, Text = text, ForeColor = color, FontSize = 16 });
            Label("StatusTitle", 12, "STATUS  /  " + screenName, "#A5D9EC");
            for (int i = 0; i < tagNames.Length; i++)
            {
                string tag = tagNames[i];
                var info = tags[tag].SingleOrDefault();
                if (info == null || !string.Equals(info.HmiDataType, "Bool", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Expected an existing unique Bool tag: " + tag);
                int y = 58 + 50 * i;
                Label("Signal_" + i, y, tag, "#F1F6FA");
                string lamp = "State_" + i;
                items.Add(new UnifiedShapeSpec { Type = "Rectangle", Name = lamp, Left = 660, Top = y + 4,
                    Width = 98, Height = 24, BorderWidth = 1, BorderColor = "#77919C", BackColor = "#425468" });
                bindings.Add(new UnifiedDynamizationSpec { ShapeName = lamp, PropertyName = "BackColor", TagName = tag,
                    ValueToColor = new Dictionary<string, string> { ["0"] = "#425468", ["1"] = "#32D7A3" } });
            }
            if (!apply) return new { screenName, items, bindings, changed = false };
            RequireHardwareProject(expectedProjectPath);
            if (hmi.Screens.Find(screenName) != null) throw new InvalidOperationException("Screen name occupied.");
            return InTransaction<object>("Create status screen", () =>
            {
            var result = shapes.CreateShapes(hmiDeviceName, screenName, items, true, 800, 480, "#112D42");
            if (!result.ScreenCreated || result.SucceededCount != items.Count)
                throw new InvalidOperationException("Incomplete screen. Inspect before retrying. " +
                    string.Join(" | ", result.Items.Where(i => !i.Success).Select(i => i.Error)));
            var dynamics = shapes.CreateDynamizations(hmiDeviceName, screenName, bindings);
            var audit = shapes.InspectScreenDynamics(hmiDeviceName, screenName);
            if (dynamics.SucceededCount != bindings.Count || audit.ScreenObjectCount != items.Count ||
                audit.TagDynamizationCount != tagNames.Length || tagNames.Any(t => !audit.TagReferenceCounts.ContainsKey(t)))
                throw new InvalidOperationException("Screen binding mismatch; nothing was created.");
            return new { screenName, changed = true, saved = false, audit };
            });
        }

        public object SetStartScreen(string expectedProjectPath, string hmiDeviceName, string screenName, string? expectedCurrent)
        {
            lock (_hardwareLock)
            {
                RequireHardwareProject(expectedProjectPath);
                var hmi = GetUnifiedSoftware(hmiDeviceName) as HmiSoftware ?? throw new ArgumentException("Unified panel not found.");
                var screen = hmi.Screens.Find(screenName) ?? throw new ArgumentException("Select an existing root screen.");
                var settings = hmi.RuntimeSettings;
                var current = settings.StartScreen ?? string.Empty;
                if (expectedCurrent == null)
                    return new { current, target = screen.Name, changed = false, saved = false };
                if (current != expectedCurrent) throw new InvalidOperationException("Start screen changed. Preview again.");
                if (current != screen.Name)
                {
                    settings.StartScreen = screen.Name;
                    if (settings.StartScreen != screen.Name) throw new InvalidOperationException("Start screen readback failed.");
                }
                return new { previous = current, current = settings.StartScreen, changed = current != screen.Name, saved = false };
            }
        }

        public object CheckLayout(string hmiDeviceName, string screenName)
        {
            var hmi = GetUnifiedSoftware(hmiDeviceName) as HmiSoftware ?? throw new ArgumentException("Unified panel not found.");
            var screen = hmi.Screens.Find(screenName) ?? throw new ArgumentException("Screen not found.");
            long width = screen.Width, height = screen.Height;
            var bounds = new List<(string name, long x, long y, long right, long bottom)>();
            var outside = new List<string>();
            var unsupported = new List<string>();
            var intersections = new List<object>();
            foreach (var item in screen.ScreenItems)
            {
                string name = item.Name;
                var raw = new[] { "Left", "Top", "Width", "Height" }.Select(a => TryAttribute(item, a)).ToArray();
                if (raw.Any(v => v == null)) { unsupported.Add(name); continue; }
                long x = Convert.ToInt64(raw[0]), y = Convert.ToInt64(raw[1]);
                long right = x + Convert.ToInt64(raw[2]), bottom = y + Convert.ToInt64(raw[3]);
                if (x < 0 || y < 0 || right > width || bottom > height) outside.Add(name);
                foreach (var other in bounds)
                {
                    long w = Math.Min(right, other.right) - Math.Max(x, other.x);
                    long h = Math.Min(bottom, other.bottom) - Math.Max(y, other.y);
                    if (w > 0 && h > 0) intersections.Add(new { first = other.name, second = name, area = w * h });
                }
                bounds.Add((name, x, y, right, bottom));
            }
            return new { screenName, width, height, checkedCount = bounds.Count, outside, intersections, unsupported };
        }
    }
}

using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.HmiUnified.UI.Screens;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaMcpServer.Models.Unified;
using TiaMcpServer.Validation;

namespace TiaMcpServer.Siemens.Unified
{
    public interface IUnifiedHmiService
    {
        IReadOnlyList<UnifiedDeviceInfo> ListDevices();
        IReadOnlyList<UnifiedScreenInfo> ListScreens(string deviceName);
        UnifiedReferenceScreen InspectScreen(string deviceName, string screenName);
        IReadOnlyList<string> InspectScreenItemCapabilities(string deviceName, string screenName);
        IReadOnlyList<string> InspectItemAttributes(string deviceName, string screenName, string itemName);
        IReadOnlyList<UnifiedFaceplateInfo> ListFaceplates(string deviceName);
        UnifiedValidationResult Validate(UnifiedScreenPlan plan);
        UnifiedCreationReport Create(UnifiedScreenPlan plan);
    }

    public sealed class UnifiedHmiService : IUnifiedHmiService
    {
        private readonly Portal portal;
        private readonly UnifiedCompatibilityService api;
        private readonly UnifiedScreenPlanValidator validator;
        private readonly ILogger<UnifiedHmiService>? logger;

        public UnifiedHmiService(Portal portal, UnifiedCompatibilityService api, UnifiedScreenPlanValidator validator, ILogger<UnifiedHmiService>? logger = null)
        { this.portal = portal; this.api = api; this.validator = validator; this.logger = logger; }

        public IReadOnlyList<UnifiedDeviceInfo> ListDevices()
        {
            var result = new List<UnifiedDeviceInfo>();
            foreach (var device in portal.GetDevices())
            {
                object? software = portal.GetUnifiedSoftware(device.Name);
                if (software == null) continue;
                result.Add(new UnifiedDeviceInfo { Name = device.Name, Path = device.Name, Type = software.GetType().FullName ?? software.GetType().Name, Version = api.OptionalProperty(software, "Version")?.ToString(), SoftwareName = api.OptionalProperty(software, "Name")?.ToString() ?? device.Name, ScreenCount = GetScreens(software).Count, AccessAvailable = true, LicenseAvailable = null });
            }
            return result;
        }

        public IReadOnlyList<UnifiedScreenInfo> ListScreens(string deviceName)
        {
            object software = RequireSoftware(deviceName);
            return GetScreens(software).Select(s => ToScreenInfo(s, deviceName)).ToList();
        }

        public UnifiedReferenceScreen InspectScreen(string deviceName, string screenName)
        {
            object screen = RequireScreen(RequireSoftware(deviceName), screenName);
            var result = new UnifiedReferenceScreen { Screen = ToScreenInfo(screen, deviceName) };
            object? items = api.OptionalProperty(screen, "ScreenItems", "Items");
            foreach (object item in api.Enumerate(items))
            {
                bool scripts = HasAny(item, "PropertyEventHandlers", "EventHandlers");
                bool dynamics = HasAny(item, "Dynamizations");
                var entry = new UnifiedReferenceObject { Name = NameOf(item), Type = item.GetType().Name, Classification = validator.ClassifyReferenceObject(item.GetType().Name, dynamics, scripts, scripts, false) };
                var properties = new[] { "Left", "Top", "Width", "Height", "X1", "Y1", "X2", "Y2", "CenterX", "CenterY", "Radius", "RadiusX", "RadiusY", "Font", "FontSize", "HorizontalAlignment", "ForegroundColor", "BackgroundColor", "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor", "AlternateBorderColor", "LineColor", "LineWidth", "BorderWidth", "Opacity", "RotationAngle", "Graphic", "GraphicStretchMode", "Padding", "Visible" };
                // Plain attributes are read in one round trip; parts such as Font one by one.
                var attributes = ReadAttributes(item, properties);
                foreach (string property in properties)
                {
                    object? value = attributes.TryGetValue(property, out var read) ? read : api.OptionalProperty(item, property);
                    if (value != null) entry.Properties[property] = value;
                }
                object? points = api.OptionalProperty(item, "Points");
                if (points != null)
                {
                    entry.Properties["Points"] = api.Enumerate(points)
                        .Select(point => new Dictionary<string, object?>
                        {
                            ["X"] = api.OptionalProperty(point, "X"),
                            ["Y"] = api.OptionalProperty(point, "Y")
                        })
                        .ToList();
                }
                result.Objects.Add(entry);
            }
            return result;
        }

        /// <summary>Read-only: every attribute (name=value) and composition of one
        /// screen item, or of the screen itself when itemName is empty. Nested
        /// compositions are listed one level deep with their members' names.</summary>
        public IReadOnlyList<string> InspectItemAttributes(string deviceName, string screenName, string itemName)
        {
            object screenObject = RequireScreen(RequireSoftware(deviceName), screenName);
            IEngineeringObject target;
            if (string.IsNullOrEmpty(itemName))
            {
                target = (IEngineeringObject)screenObject;
            }
            else
            {
                object? found = api.Enumerate(api.OptionalProperty(screenObject, "ScreenItems", "Items"))
                    .FirstOrDefault(i => string.Equals(NameOf(i), itemName, StringComparison.OrdinalIgnoreCase));
                target = (IEngineeringObject)(found ?? throw new InvalidOperationException($"Item '{itemName}' not found."));
            }
            var result = new List<string> { "Type=" + target.GetType().FullName };
            foreach (var attribute in target.GetAttributeInfos())
            {
                string text;
                try
                {
                    object? value = target.GetAttribute(attribute.Name);
                    text = value switch
                    {
                        null => "null",
                        IEngineeringObject eo => "{" + eo.GetType().Name + "}",
                        _ => value.ToString() ?? ""
                    };
                    if (value is IEngineeringObject mlt)
                    {
                        // multilingual text: show its items
                        var items = api.OptionalProperty(mlt, "Items");
                        if (items != null)
                        {
                            text += " " + string.Join(" | ", api.Enumerate(items).Select(it =>
                                (api.OptionalProperty(it, "Language")?.ToString() ?? "?") + ":" + (api.OptionalProperty(it, "Text")?.ToString() ?? "")));
                        }
                    }
                }
                catch (Exception ex) { text = "<" + ex.GetType().Name + ">"; }
                if (text.Length > 300) text = text.Substring(0, 300) + "...";
                result.Add("attr " + attribute.Name + "=" + text + " (" + attribute.AccessMode + ")");
            }
            foreach (var composition in target.GetCompositionInfos())
            {
                string members = "";
                try
                {
                    var comp = target.GetComposition(composition.Name) as System.Collections.IEnumerable;
                    if (comp != null)
                    {
                        var names = new List<string>();
                        foreach (object m in comp)
                        {
                            names.Add(NameOf(m) + ":" + m.GetType().Name);
                            if (names.Count >= 400) break;
                            // custom widget interface members and groups: show their own attributes
                            if ((composition.Name == "Interface" || m.GetType().Name.Contains("Group")) && m is IEngineeringObject sub)
                            {
                                foreach (var a in sub.GetAttributeInfos())
                                {
                                    string v;
                                    try { v = sub.GetAttribute(a.Name)?.ToString() ?? "null"; } catch { v = "<err>"; }
                                    if (v.Length > 120) v = v.Substring(0, 120) + "...";
                                    result.Add("  sub " + composition.Name + "/" + NameOf(m) + " " + a.Name + "=" + v);
                                }
                                foreach (var ci in sub.GetCompositionInfos())
                                {
                                    try
                                    {
                                        var sc = sub.GetComposition(ci.Name) as System.Collections.IEnumerable;
                                        var sn = new List<string>();
                                        if (sc != null) foreach (object x in sc) { sn.Add(NameOf(x) + ":" + x.GetType().Name); if (sn.Count >= 100) break; }
                                        result.Add("  sub " + composition.Name + "/" + NameOf(m) + " comp " + ci.Name + " [" + string.Join(", ", sn) + "]");
                                    }
                                    catch { }
                                }
                            }
                        }
                        members = string.Join(", ", names);
                    }
                }
                catch (Exception ex) { members = "<" + ex.GetType().Name + ">"; }
                result.Add("comp " + composition.Name + " [" + members + "]");
            }
            return result;
        }

        public IReadOnlyList<string> InspectScreenItemCapabilities(string deviceName, string screenName)
        {
            object screenObject = RequireScreen(RequireSoftware(deviceName), screenName);
            var screen = screenObject as HmiScreen ?? throw new InvalidOperationException($"Screen '{screenName}' is not a Unified HmiScreen.");
            var items = screen.ScreenItems;
            var result = new List<string>
            {
                $"Count={items.Count}; IsReadOnly={items.IsReadOnly}"
            };

            foreach (var invocation in ((IEngineeringComposition)items).GetInvocationInfos())
            {
                result.Add($"Composition invocation: {invocation.Name}; Type={invocation.Type}; Parameters={string.Join(",", invocation.ParameterInfos.Select(parameter => parameter.ToString()))}");
            }

            foreach (var pair in new[] { (Label: "First", Item: items.First()), (Label: "Last", Item: items.Last()) })
            {
                var engineeringObject = (IEngineeringObject)pair.Item;
                result.Add($"{pair.Label}: {pair.Item.Name}; Type={pair.Item.GetType().FullName}; TabIndex={pair.Item.TabIndex}");
                foreach (var invocation in engineeringObject.GetInvocationInfos())
                {
                    result.Add($"{pair.Label} invocation: {invocation.Name}; Type={invocation.Type}; Parameters={string.Join(",", invocation.ParameterInfos.Select(parameter => parameter.ToString()))}");
                }
                foreach (var attribute in engineeringObject.GetAttributeInfos())
                {
                    string lowered = attribute.Name.ToLowerInvariant();
                    if (!(lowered.Contains("order") || lowered.Contains("layer") || lowered.Contains("front") || lowered.Contains("back") || lowered.Contains("index") || lowered.Contains("position"))) continue;
                    object? value = null;
                    try { value = engineeringObject.GetAttribute(attribute.Name); } catch { }
                    result.Add($"{pair.Label} attribute: {attribute.Name}={value}; Access={attribute.AccessMode}");
                }
            }

            return result;
        }

        public IReadOnlyList<UnifiedFaceplateInfo> ListFaceplates(string deviceName)
        {
            RequireSoftware(deviceName);
            var types = portal.ProjectLibraryTypes();
            var faceplates = types.Where(t => t.Kind.IndexOf("Faceplate", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            // When TIA does not tell faceplates apart, list every library type with its kind.
            return (faceplates.Count > 0 ? faceplates : types).Select(t =>
            {
                var info = new UnifiedFaceplateInfo
                {
                    Name = t.Name, Path = t.Path, Status = t.Kind, Modified = false,
                    DefaultVersion = t.DefaultVersion, ReleasedVersion = t.DefaultVersion
                };
                foreach (var version in t.Versions) info.Versions.Add(version);
                return info;
            }).ToList();
        }

        public UnifiedValidationResult Validate(UnifiedScreenPlan plan)
        {
            var result = validator.Validate(plan, portal.CurrentProjectPath);
            if (!result.IsValid) return result;
            object? software = portal.GetUnifiedSoftware(plan.HmiDeviceName);
            if (software == null) result.Errors.Add(Issue("HMI_NOT_FOUND", $"Unified HMI device '{plan.HmiDeviceName}' was not found."));
            else
            {
                var screens = GetScreens(software);
                if (!screens.Any(s => NameOf(s).Equals(plan.ReferenceScreenName, StringComparison.OrdinalIgnoreCase))) result.Errors.Add(Issue("REFERENCE_NOT_FOUND", $"Reference screen '{plan.ReferenceScreenName}' was not found."));
                if (screens.Any(s => NameOf(s).Equals(plan.NewScreenName, StringComparison.OrdinalIgnoreCase))) result.Errors.Add(Issue("SCREEN_EXISTS", $"Screen '{plan.NewScreenName}' already exists; overwrite is forbidden."));
                ResolveFaceplates(plan, software, result);
                ResolveTags(plan, software, result);
            }
            return result;
        }

        public UnifiedCreationReport Create(UnifiedScreenPlan plan)
        {
            logger?.LogInformation("Starting Unified screen operation for {Screen}", plan.NewScreenName);
            var validation = Validate(plan);
            if (!validation.IsValid) throw new UnifiedApiException("validation", string.Join("; ", validation.Errors.Select(e => e.Message)));
            var report = new UnifiedCreationReport { SafeMode = plan.SafeMode, DryRun = plan.DryRun, WorkingProjectPath = plan.WorkingProjectPath, HmiDevice = plan.HmiDeviceName, ReferenceScreen = plan.ReferenceScreenName };
            report.Warnings.AddRange(validation.Warnings.Select(w => w.Message));
            if (plan.DryRun) { report.Success = true; report.OperationLog.Add("Dry run completed. No TIA Portal objects were created or modified."); return report; }
            EnsureWorkingCopy(plan);
            object software = RequireSoftware(plan.HmiDeviceName);
            var before = Signatures(software);
            object? createdScreen = null;
            var createdObjects = new List<object>();
            try
            {
                object screens = api.RequireProperty(software, "create-screen", "Screens");
                createdScreen = api.InvokeCreate(screens, "create-screen", plan.NewScreenName);
                report.CreatedScreen = plan.NewScreenName;
                api.TrySet(createdScreen, "Width", plan.Width); api.TrySet(createdScreen, "Height", plan.Height);
                object items = api.RequireProperty(createdScreen, "create-items", "ScreenItems", "Items");
                foreach (var item in plan.Items)
                {
                    try
                    {
                        object created = CreateItem(items, item);
                        createdObjects.Add(created); ApplyGeometry(created, item);
                        report.CreatedObjects++; if (item.Type == UnifiedScreenItemType.Faceplate) report.CreatedFaceplates++; else report.CreatedStaticObjects++;
                        report.OperationLog.Add($"Created object: {item.Name}");
                        foreach (var binding in item.Bindings) Bind(created, binding, report);
                    }
                    catch (UnifiedApiException ex) when (item.Optional) { report.Warnings.Add(ex.Message); }
                }
                var after = Signatures(software).Where(p => !p.Key.Equals(plan.NewScreenName, StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                report.ExistingScreenChanges = CountChanges(before, after);
                if (report.ExistingScreenChanges != 0) throw new UnifiedApiException("integrity", "Existing screen signatures changed.");
                if (plan.CompileAfterCreation) Compile(software, report);
                if (plan.SaveAfterCreation) { if (!portal.SaveProject()) throw new UnifiedApiException("save", "The working project could not be saved."); report.Save.Executed = true; report.Save.Success = true; }
                report.Success = !report.Compile.Executed || report.Compile.Success;
                return report;
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Unified screen creation failed; rolling back newly created objects.");
                report.Rollback.Executed = createdScreen != null;
                if (createdScreen != null) { try { api.DeleteCreated(createdScreen, "rollback"); report.Rollback.Success = true; } catch (Exception rollback) { report.Rollback.Success = false; report.Rollback.Messages.Add(rollback.Message); } }
                throw new UnifiedApiException("create", $"{ex.Message} Rollback success: {report.Rollback.Success}.", ex);
            }
        }

        private object CreateItem(object items, UnifiedScreenItemPlan item)
        {
            object created;
            try { created = api.InvokeCreate(items, "create-item", item.Type.ToString(), item.Name); }
            catch (UnifiedApiException) { created = api.InvokeCreate(items, "create-item", item.Name, item.Type.ToString()); }
            if (item.Type == UnifiedScreenItemType.Faceplate) api.SetRequired(created, "faceplate", "FaceplateType", item.FaceplateType);
            if (item.Text != null && !api.TrySet(created, "Text", item.Text)) throw new UnifiedApiException("create-item", $"Text is unsupported for '{item.Name}'.");
            foreach (var property in item.Properties) api.SetRequired(created, "item-property", property.Key, property.Value);
            return created;
        }

        private void ApplyGeometry(object created, UnifiedScreenItemPlan item)
        {
            api.TrySet(created, "Left", item.X1 ?? item.X); api.TrySet(created, "Top", item.Y1 ?? item.Y);
            if (item.X2.HasValue) api.TrySet(created, "EndX", item.X2.Value); if (item.Y2.HasValue) api.TrySet(created, "EndY", item.Y2.Value);
            if (item.Width > 0) api.TrySet(created, "Width", item.Width); if (item.Height > 0) api.TrySet(created, "Height", item.Height);
        }

        private void Bind(object created, UnifiedTagBinding binding, UnifiedCreationReport report)
        {
            object interfaces = api.RequireProperty(created, "binding", "Interface", "Interfaces", "InterfaceMembers");
            object? member = api.Enumerate(interfaces).SingleOrDefault(i => NameOf(i).Equals(binding.InterfaceMember, StringComparison.Ordinal));
            if (member == null) throw new UnifiedApiException("binding", $"Interface member '{binding.InterfaceMember}' does not exist on '{NameOf(created)}'.");
            if (!api.TrySet(member, "Tag", binding.Tag) && !api.TrySet(member, "Value", binding.Tag)) throw new UnifiedApiException("binding", $"No supported tag binding property exists for '{binding.InterfaceMember}'.");
            report.ResolvedBindings++;
        }

        private void Compile(object software, UnifiedCreationReport report)
        {
            report.Compile.Executed = true;
            global::Siemens.Engineering.Compiler.CompilerResult result;
            try { result = portal.CompileUnifiedSoftware(software); }
            catch (Exception ex) { throw new UnifiedApiException("compile", ex.Message, ex); }
            string text = $"State={result.State}, errors={result.ErrorCount}, warnings={result.WarningCount}";
            report.Compile.Success = result.ErrorCount == 0 && result.State.ToString() != "Error";
            if (!report.Compile.Success) { report.Compile.Errors.Add(text); throw new UnifiedApiException("compile", text); }
        }

        private void EnsureWorkingCopy(UnifiedScreenPlan plan)
        {
            if (!plan.SafeMode) throw new UnifiedApiException("safe-mode", "SafeMode cannot be disabled.");
            if (string.IsNullOrWhiteSpace(portal.CurrentProjectPath)) throw new UnifiedApiException("safe-mode", "The original project path cannot be verified; operation stopped before modification.");
            string current = Path.GetFullPath(portal.CurrentProjectPath); string working = Path.GetFullPath(plan.WorkingProjectPath);
            if (string.Equals(current, working, StringComparison.OrdinalIgnoreCase)) return;
            if (!portal.SaveAsProject(working)) throw new UnifiedApiException("safe-mode", "TIA Openness could not create/open the requested working copy; operation stopped before screen creation.");
            string? copied = portal.CurrentProjectPath;
            if (copied == null || !string.Equals(Path.GetFullPath(copied), working, StringComparison.OrdinalIgnoreCase)) throw new UnifiedApiException("safe-mode", "Working-copy identity could not be verified after SaveAs.");
        }

        private void ResolveFaceplates(UnifiedScreenPlan plan, object software, UnifiedValidationResult result)
        {
            var requested = plan.Items.Where(i => i.Type == UnifiedScreenItemType.Faceplate).ToList(); if (requested.Count == 0) return;
            IReadOnlyList<UnifiedFaceplateInfo> available;
            try { available = ListFaceplates(plan.HmiDeviceName); } catch (Exception ex) { result.Errors.Add(Issue("FACEPLATE_API_UNAVAILABLE", ex.Message)); return; }
            foreach (var item in requested)
            {
                var matches = available.Where(f => f.Path.Equals(item.FaceplateType, StringComparison.OrdinalIgnoreCase) || f.Name.Equals(item.FaceplateType, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 0) result.Errors.Add(Issue("FACEPLATE_NOT_FOUND", $"Faceplate '{item.FaceplateType}' was not found."));
                else if (matches.Count > 1 && !matches.Any(m => m.Path.Equals(item.FaceplateType, StringComparison.OrdinalIgnoreCase))) result.Errors.Add(Issue("FACEPLATE_AMBIGUOUS", $"Faceplate '{item.FaceplateType}' is ambiguous: {string.Join(", ", matches.Select(m => m.Path))}."));
                else
                {
                    var match = matches.First();
                    if (string.IsNullOrWhiteSpace(match.ReleasedVersion) && string.Equals(item.FaceplateVersion ?? "released", "released", StringComparison.OrdinalIgnoreCase)) result.Errors.Add(Issue("VERSION_NOT_RELEASED", $"Faceplate '{item.FaceplateType}' has no released version."));
                    else result.ResolvedFaceplates.Add(match.Path);
                    foreach (var binding in item.Bindings) if (!match.Interfaces.Any(i => i.Split(':')[0].Equals(binding.InterfaceMember, StringComparison.Ordinal))) result.Errors.Add(Issue("INTERFACE_NOT_FOUND", $"Interface '{binding.InterfaceMember}' does not exist on '{match.Path}'."));
                }
            }
        }

        private void ResolveTags(UnifiedScreenPlan plan, object software, UnifiedValidationResult result)
        {
            var bindings = plan.Items.SelectMany(i => i.Bindings).ToList();
            if (bindings.Count == 0) return;
            object? composition = api.OptionalProperty(software, "Tags", "HmiTags", "TagTables");
            if (composition == null) { result.Errors.Add(Issue("TAG_API_UNAVAILABLE", "The installed Unified API does not expose a readable tag composition for validation.")); return; }
            var names = new HashSet<string>(api.Enumerate(composition).Select(NameOf), StringComparer.Ordinal);
            foreach (var binding in bindings)
            {
                if (!names.Contains(binding.Tag)) result.Errors.Add(Issue("TAG_NOT_FOUND", $"Tag '{binding.Tag}' was not found by exact name."));
                else result.ResolvedTags.Add(binding.Tag);
            }
        }

        // Listing the attributes is a slow round trip; items of one type share the list.
        private readonly Dictionary<Type, List<string>> _inspectedAttributes = new Dictionary<Type, List<string>>();

        private Dictionary<string, object?> ReadAttributes(object item, string[] wanted)
        {
            var result = new Dictionary<string, object?>();
            if (item is not IEngineeringObject engineering) return result;
            if (!_inspectedAttributes.TryGetValue(item.GetType(), out var names))
            {
                names = engineering.GetAttributeInfos().Select(a => a.Name).Intersect(wanted).ToList();
                _inspectedAttributes[item.GetType()] = names;
            }
            try
            {
                var values = engineering.GetAttributes(names);
                for (var i = 0; i < names.Count; i++) result[names[i]] = values[i];
            }
            catch (Exception) { result.Clear(); }
            return result;
        }

        // The collections always exist; what matters is whether they hold anything.
        private bool HasAny(object target, params string[] collections) => collections.Any(name =>
        {
            var collection = api.OptionalProperty(target, name);
            return collection != null && api.OptionalProperty(collection, "Count") is int count && count > 0;
        });

        private object RequireSoftware(string name) => portal.GetUnifiedSoftware(name) ?? throw new UnifiedApiException("device", $"Unified HMI device '{name}' was not found or is inaccessible.");
        private List<object> GetScreens(object software) => api.Enumerate(api.RequireProperty(software, "screens", "Screens")).ToList();
        private object RequireScreen(object software, string name) => GetScreens(software).SingleOrDefault(s => NameOf(s).Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new UnifiedApiException("screen", $"Screen '{name}' was not found.");
        private UnifiedScreenInfo ToScreenInfo(object screen, string group)
        {
            object? items = api.OptionalProperty(screen, "ScreenItems", "Items");
            object? backColor = screen is HmiScreen typedScreen
                ? typedScreen.BackColor
                : api.OptionalProperty(screen, "BackColor");
            return new UnifiedScreenInfo
            {
                Name = NameOf(screen),
                Path = group + "/" + NameOf(screen),
                Group = group,
                Width = Number(api.OptionalProperty(screen, "Width")),
                Height = Number(api.OptionalProperty(screen, "Height")),
                BackColor = backColor,
                ObjectCount = api.Enumerate(items).Count(),
                ScreenType = screen.GetType().FullName,
                HasScriptsOrEvents = HasAny(screen, "PropertyEventHandlers", "EventHandlers"),
                ReadOnly = true
            };
        }
        private Dictionary<string, string> Signatures(object software) => GetScreens(software).ToDictionary(NameOf, s => string.Join("|", api.Enumerate(api.OptionalProperty(s, "ScreenItems", "Items")).Select(i => NameOf(i) + ":" + i.GetType().FullName).OrderBy(x => x)), StringComparer.OrdinalIgnoreCase);
        private static int CountChanges(Dictionary<string, string> before, Dictionary<string, string> after) => before.Count(p => !after.TryGetValue(p.Key, out string? value) || value != p.Value) + after.Keys.Count(k => !before.ContainsKey(k));
        private static string NameOf(object value) => value.GetType().GetProperty("Name")?.GetValue(value)?.ToString() ?? value.ToString() ?? string.Empty;
        private static double? Number(object? value) => value == null ? null : Convert.ToDouble(value);
        private static UnifiedIssue Issue(string code, string message) => new UnifiedIssue { Code = code, Message = message };
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TiaMcpServer.Models.Unified;

namespace TiaMcpServer.Validation
{
    public sealed class UnifiedScreenPlanValidator
    {
        private static readonly Regex ValidName = new Regex(@"^[^\\/:*?\""<>|\x00-\x1F]+$", RegexOptions.Compiled);

        public UnifiedValidationResult Validate(UnifiedScreenPlan plan, string? originalProjectPath = null)
        {
            var result = new UnifiedValidationResult { EstimatedObjectCount = plan?.Items?.Count ?? 0 };
            if (plan == null) { Error(result, "PLAN_REQUIRED", "The screen plan is required."); return result; }
            if (plan.UnknownFields?.Count > 0) Error(result, "UNKNOWN_FIELDS", $"Unknown plan fields: {string.Join(", ", plan.UnknownFields.Keys)}.");
            if (!plan.SafeMode) Error(result, "SAFE_MODE_REQUIRED", "SafeMode must remain enabled for screen creation.");
            if (string.IsNullOrWhiteSpace(plan.WorkingProjectPath)) Error(result, "WORKING_COPY_REQUIRED", "A working project path is required.");
            if (!string.IsNullOrWhiteSpace(originalProjectPath) && SamePath(plan.WorkingProjectPath, originalProjectPath!)) Error(result, "ORIGINAL_PROJECT_PROTECTED", "The working project path resolves to the original project.");
            Required(result, plan.HmiDeviceName, "HMI_DEVICE_REQUIRED", "An HMI device name is required.");
            Required(result, plan.ReferenceScreenName, "REFERENCE_REQUIRED", "A reference screen is required.");
            Required(result, plan.NewScreenName, "SCREEN_NAME_REQUIRED", "A new screen name is required.");
            if (!string.IsNullOrWhiteSpace(plan.NewScreenName) && !ValidName.IsMatch(plan.NewScreenName)) Error(result, "INVALID_SCREEN_NAME", "The new screen name contains invalid characters.", plan.NewScreenName);
            if (plan.Width <= 0 || plan.Height <= 0 || plan.Width > 16384 || plan.Height > 16384) Error(result, "INVALID_DIMENSIONS", "Screen dimensions must be between 1 and 16384.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in plan.Items ?? new List<UnifiedScreenItemPlan>())
            {
                if (item.UnknownFields?.Count > 0) Error(result, "UNKNOWN_ITEM_FIELDS", $"Unknown fields on '{item.Name}': {string.Join(", ", item.UnknownFields.Keys)}.", item.Name);
                if (string.IsNullOrWhiteSpace(item.Name)) Error(result, "ITEM_NAME_REQUIRED", "Every item requires a name.");
                else if (!names.Add(item.Name)) Error(result, "DUPLICATE_ITEM", "Item names must be unique.", item.Name);
                ValidateBounds(plan, item, result);
                if (item.Type == UnifiedScreenItemType.Faceplate && string.IsNullOrWhiteSpace(item.FaceplateType)) Error(result, "FACEPLATE_REQUIRED", "A faceplate item requires faceplateType.", item.Name);
                var members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var binding in item.Bindings ?? new List<UnifiedTagBinding>())
                {
                    if (binding.UnknownFields?.Count > 0) Error(result, "UNKNOWN_BINDING_FIELDS", $"Unknown binding fields: {string.Join(", ", binding.UnknownFields.Keys)}.", item.Name);
                    if (string.IsNullOrWhiteSpace(binding.InterfaceMember) || string.IsNullOrWhiteSpace(binding.Tag)) Error(result, "INVALID_BINDING", "Bindings require interfaceMember and tag.", item.Name);
                    else if (!members.Add(binding.InterfaceMember)) Error(result, "DUPLICATE_BINDING", "An interface member may only be bound once.", item.Name);
                }
            }
            if (result.EstimatedObjectCount > 500) result.Warnings.Add(new UnifiedIssue { Code = "PERFORMANCE", Message = "More than 500 objects may affect Unified runtime performance." });
            DetectOverlaps(plan.Items ?? new List<UnifiedScreenItemPlan>(), result);
            return result;
        }

        public ReferenceObjectClassification ClassifyReferenceObject(string typeName, bool hasDynamics, bool hasEvents, bool hasScripts, bool hasExternalReference)
        {
            if (hasDynamics || hasEvents || hasScripts || hasExternalReference) return ReferenceObjectClassification.DoNotCopy;
            if (Regex.IsMatch(typeName ?? string.Empty, "background|header|footer|frame|logo|navigation", RegexOptions.IgnoreCase)) return ReferenceObjectClassification.ReusableStatic;
            return ReferenceObjectClassification.ReferenceOnly;
        }

        private static void ValidateBounds(UnifiedScreenPlan plan, UnifiedScreenItemPlan item, UnifiedValidationResult result)
        {
            double x = item.X1 ?? item.X, y = item.Y1 ?? item.Y;
            double right = item.X2 ?? (item.X + item.Width), bottom = item.Y2 ?? (item.Y + item.Height);
            if (x < 0 || y < 0 || right < x || bottom < y) Error(result, "INVALID_COORDINATES", "Coordinates and dimensions must be non-negative.", item.Name);
            else if (right > plan.Width || bottom > plan.Height) Error(result, "OUT_OF_BOUNDS", "The item extends outside the screen.", item.Name);
        }

        private static void DetectOverlaps(IList<UnifiedScreenItemPlan> items, UnifiedValidationResult result)
        {
            for (int i = 0; i < items.Count; i++) for (int j = i + 1; j < items.Count; j++)
            {
                var a = items[i]; var b = items[j];
                if (a.Width > 0 && a.Height > 0 && b.Width > 0 && b.Height > 0 && a.X < b.X + b.Width && a.X + a.Width > b.X && a.Y < b.Y + b.Height && a.Y + a.Height > b.Y)
                    result.Warnings.Add(new UnifiedIssue { Code = "OVERLAP", Message = $"Items '{a.Name}' and '{b.Name}' overlap." });
            }
        }

        private static bool SamePath(string first, string second) => string.Equals(Path.GetFullPath(first).TrimEnd('\\'), Path.GetFullPath(second).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        private static void Required(UnifiedValidationResult result, string value, string code, string message) { if (string.IsNullOrWhiteSpace(value)) Error(result, code, message); }
        private static void Error(UnifiedValidationResult result, string code, string message, string? name = null) => result.Errors.Add(new UnifiedIssue { Code = code, Message = message, ObjectName = name });
    }
}

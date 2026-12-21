using Microsoft.Extensions.Logging;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HmiUnified.HmiConnections;
using Siemens.Engineering.HmiUnified.HmiTags;
using Siemens.Engineering.HmiUnified.UI.Base;
using Siemens.Engineering.HmiUnified.UI.Dynamization;
using Siemens.Engineering.HmiUnified.UI.Dynamization.Tag;
using Siemens.Engineering.HmiUnified.UI.Dynamization.Script;
using Siemens.Engineering.HmiUnified.UI.Screens;
using Siemens.Engineering.HmiUnified.UI.Shapes;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using TiaMcpServer.Models.Unified;

namespace TiaMcpServer.Siemens.Unified
{
    public interface IUnifiedShapeService
    {
        UnifiedShapeBatchResult CreateShapes(string hmiDeviceName, string screenName, IReadOnlyList<UnifiedShapeSpec> shapes, bool createScreenIfMissing, uint? screenWidth, uint? screenHeight, string? screenBackColor = null);
        UnifiedShapeBatchResult CreateProtectedFillPolygons(string hmiDeviceName, string screenName, int expectedScreenObjectCount, IReadOnlyList<UnifiedShapeSpec> polygons, IReadOnlyList<UnifiedShapeSpec> lineOverlays, bool makeAllPolygonsBorderless);
        UnifiedShapeBatchResult RepairPolygonGeometry(string hmiDeviceName, string screenName, int expectedScreenObjectCount, IReadOnlyList<UnifiedShapeSpec> polygons);
        UnifiedScreenCloneResult CloneScreenWithGradient(string hmiDeviceName, string sourceScreenName, string targetScreenName, string backColor, string alternateBackColor, string backFillPattern);
        UnifiedPolygonGradientResult ApplyPolygonGradient(string hmiDeviceName, string screenName, string paletteSourceScreenName, string polygonNamePrefix, int expectedPolygonCount, string lightColor, string darkColor, double effectStrength, string fillPattern);
        UnifiedPolygonGradientResult VerifyPolygonGradient(string hmiDeviceName, string screenName, string paletteSourceScreenName, string polygonNamePrefix, int expectedPolygonCount, string lightColor, string darkColor, double effectStrength, string fillPattern);
        UnifiedUniformFillResult ApplyUniformFill(string hmiDeviceName, string screenName, int expectedScreenObjectCount, string fillColor);
        UnifiedUniformFillResult VerifyUniformFill(string hmiDeviceName, string screenName, int expectedScreenObjectCount, string fillColor);
        UnifiedUniformFillResult RecolourFills(string hmiDeviceName, string screenName, int expectedScreenObjectCount, string backColor, string alternateBackColor, string? backFillPattern, List<string>? onlyNames, string? screenBackColor);
        UnifiedShapeBatchResult DeleteShapes(string hmiDeviceName, string screenName, IReadOnlyList<string> names);
        IReadOnlyList<UnifiedTagInfo> ListTags(string hmiDeviceName);
        IReadOnlyList<string> ListTagTables(string hmiDeviceName);
        IReadOnlyList<UnifiedConnectionInfo> ListConnections(string hmiDeviceName);
        UnifiedConnectionWriteResult UpsertConnection(string hmiDeviceName, UnifiedConnectionSpec spec);
        UnifiedScreenDynamicsReport InspectScreenDynamics(string hmiDeviceName, string screenName);
        UnifiedTagBatchResult CreateTags(string hmiDeviceName, IReadOnlyList<UnifiedTagSpec> tags);
        UnifiedTagBatchResult DeleteTags(string hmiDeviceName, IReadOnlyList<string> names);
        bool DeleteScreen(string hmiDeviceName, string screenName);
        bool DeleteScreenIfExists(string hmiDeviceName, string screenName);
        UnifiedShapeBatchResult CreateDynamizations(string hmiDeviceName, string screenName, IReadOnlyList<UnifiedDynamizationSpec> specs);
    }

    public sealed class UnifiedShapeService : IUnifiedShapeService
    {
        private readonly Portal portal;
        private readonly ILogger<UnifiedShapeService>? logger;

        public UnifiedShapeService(Portal portal, ILogger<UnifiedShapeService>? logger = null)
        {
            this.portal = portal;
            this.logger = logger;
        }

        public UnifiedShapeBatchResult CreateShapes(string hmiDeviceName, string screenName, IReadOnlyList<UnifiedShapeSpec> shapes, bool createScreenIfMissing, uint? screenWidth, uint? screenHeight, string? screenBackColor = null)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(screenName)) throw new ArgumentException("An exact screen name is required.", nameof(screenName));
            if (shapes == null) throw new ArgumentNullException(nameof(shapes));

            var requestedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var shape in shapes)
            {
                if (string.IsNullOrWhiteSpace(shape.Name))
                {
                    throw new ArgumentException("Every Unified shape requires a non-empty name.", nameof(shapes));
                }
                if (!requestedNames.Add(shape.Name))
                {
                    throw new ArgumentException($"The batch contains the duplicate shape name '{shape.Name}'.", nameof(shapes));
                }
            }

            object? softwareObj = portal.GetUnifiedSoftware(hmiDeviceName);
            if (softwareObj is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var result = new UnifiedShapeBatchResult { HmiDeviceName = hmiDeviceName, ScreenName = screenName, RequestedCount = shapes.Count };

            HmiScreen? screen = software.Screens.Find(screenName);
            if (screen == null)
            {
                if (!createScreenIfMissing)
                {
                    throw new InvalidOperationException($"Screen '{screenName}' was not found on '{hmiDeviceName}' and createScreenIfMissing is false.");
                }

                screen = software.Screens.Create(screenName);
                result.ScreenCreated = true;
            }
            else
            {
                var existingNames = new HashSet<string>(
                    screen.ScreenItems.Select(item => item.Name),
                    StringComparer.OrdinalIgnoreCase);
                var conflicts = requestedNames.Where(existingNames.Contains).Take(10).ToList();
                if (conflicts.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Screen '{screenName}' already contains requested shape name(s): {string.Join(", ", conflicts)}. " +
                        "The batch was rejected before creating any new object; inspect or clean up the partial screen before retrying.");
                }
            }

            if (screenWidth.HasValue) screen.Width = screenWidth.Value;
            if (screenHeight.HasValue) screen.Height = screenHeight.Value;
            if (screenBackColor != null) screen.BackColor = ParseColor(screenBackColor);

            int processedCount = 0;
            foreach (var spec in shapes)
            {
                var itemResult = new UnifiedShapeItemResult { Name = spec.Name, Type = spec.Type };
                try
                {
                    CreateOne(screen, spec);
                    itemResult.Success = true;
                }
                catch (Exception ex)
                {
                    itemResult.Success = false;
                    itemResult.Error = ex.Message + (ex.InnerException != null ? " | INNER: " + ex.InnerException.Message + " | INNERTYPE: " + ex.InnerException.GetType().FullName : "");
                    try
                    {
                        screen.ScreenItems.Find(spec.Name)?.Delete();
                    }
                    catch (Exception cleanupException)
                    {
                        itemResult.Error += " | CLEANUP: " + cleanupException.Message;
                        logger?.LogWarning(cleanupException, "Failed to remove partial Unified shape {Name}", spec.Name);
                    }
                    logger?.LogWarning(ex, "Failed to create Unified shape {Name} ({Type})", spec.Name, spec.Type);
                }

                result.Items.Add(itemResult);
                processedCount++;
                if (processedCount % 10 == 0 || processedCount == shapes.Count)
                {
                    logger?.LogInformation(
                        "Unified shape batch progress for {ScreenName}: {ProcessedCount}/{RequestedCount}",
                        screenName,
                        processedCount,
                        shapes.Count);
                }
            }

            result.SucceededCount = result.Items.Count(i => i.Success);
            result.FailedCount = result.Items.Count(i => !i.Success);
            return result;
        }

        public UnifiedShapeBatchResult CreateProtectedFillPolygons(
            string hmiDeviceName,
            string screenName,
            int expectedScreenObjectCount,
            IReadOnlyList<UnifiedShapeSpec> polygons,
            IReadOnlyList<UnifiedShapeSpec> lineOverlays,
            bool makeAllPolygonsBorderless)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(screenName)) throw new ArgumentException("An exact screen name is required.", nameof(screenName));
            if (polygons == null) throw new ArgumentNullException(nameof(polygons));
            if (lineOverlays == null) throw new ArgumentNullException(nameof(lineOverlays));
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var originalItems = screen.ScreenItems.ToList();
            if (originalItems.Count != expectedScreenObjectCount)
            {
                throw new InvalidOperationException(
                    $"Screen '{screenName}' contains {originalItems.Count} objects, not the guarded expected count {expectedScreenObjectCount}; no object was changed.");
            }

            var requestedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var existingNames = new HashSet<string>(originalItems.Select(item => item.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var spec in polygons)
            {
                if (!string.Equals(spec.Type, "Polygon", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"Fill creation accepts only Polygon specs; '{spec.Name}' is '{spec.Type}'.", nameof(polygons));
                }
                if (string.IsNullOrWhiteSpace(spec.Name) || !requestedNames.Add(spec.Name))
                {
                    throw new ArgumentException($"Every fill polygon must have a unique non-empty name; duplicate '{spec.Name}'.", nameof(polygons));
                }
                if (existingNames.Contains(spec.Name))
                {
                    throw new InvalidOperationException($"Screen '{screenName}' already contains '{spec.Name}'; no object was changed.");
                }
                if (spec.Points == null || spec.Points.Count < 3)
                {
                    throw new ArgumentException($"Fill polygon '{spec.Name}' requires at least three points.", nameof(polygons));
                }
                if (spec.BorderWidth != 0)
                {
                    throw new ArgumentException($"Fill polygon '{spec.Name}' must specify borderWidth 0.", nameof(polygons));
                }
                if (spec.BackColor == null || spec.AlternateBackColor == null || spec.BackFillPattern == null)
                {
                    throw new ArgumentException($"Fill polygon '{spec.Name}' requires both fill colors and a fill pattern.", nameof(polygons));
                }
            }
            foreach (var spec in lineOverlays)
            {
                if (!string.Equals(spec.Type, "Polyline", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"Line protection accepts only Polyline specs; '{spec.Name}' is '{spec.Type}'.", nameof(lineOverlays));
                }
                if (string.IsNullOrWhiteSpace(spec.Name) || !requestedNames.Add(spec.Name))
                {
                    throw new ArgumentException($"Every line overlay must have a unique non-empty name; duplicate '{spec.Name}'.", nameof(lineOverlays));
                }
                if (existingNames.Contains(spec.Name))
                {
                    throw new InvalidOperationException($"Screen '{screenName}' already contains '{spec.Name}'; no object was changed.");
                }
                if (spec.Points == null || spec.Points.Count < 2)
                {
                    throw new ArgumentException($"Line overlay '{spec.Name}' requires at least two points.", nameof(lineOverlays));
                }
            }

            var originalPolygonWidths = originalItems
                .OfType<HmiPolygon>()
                .ToDictionary(item => item, item => item.BorderWidth);
            var created = new List<HmiScreenItemBase>();
            var result = new UnifiedShapeBatchResult
            {
                HmiDeviceName = hmiDeviceName,
                ScreenName = screenName,
                RequestedCount = polygons.Count + lineOverlays.Count
            };

            try
            {
                foreach (var spec in polygons.Concat(lineOverlays))
                {
                    HmiScreenItemBase createdItem;
                    try
                    {
                        CreateOne(screen, spec);
                        createdItem = screen.ScreenItems.Find(spec.Name)
                            ?? throw new InvalidOperationException($"Created item '{spec.Name}' was not found for verification.");
                    }
                    catch
                    {
                        try { screen.ScreenItems.Find(spec.Name)?.Delete(); } catch { }
                        throw;
                    }
                    created.Add(createdItem);
                    result.Items.Add(new UnifiedShapeItemResult { Name = spec.Name, Type = spec.Type, Success = true });
                    if (created.Count % 10 == 0 || created.Count == result.RequestedCount)
                    {
                        logger?.LogInformation("Protected fill progress for {ScreenName}: {ProcessedCount}/{RequestedCount}", screenName, created.Count, result.RequestedCount);
                    }
                }

                if (makeAllPolygonsBorderless)
                {
                    foreach (var polygon in screen.ScreenItems.OfType<HmiPolygon>()) polygon.BorderWidth = 0;
                }

                var afterItems = screen.ScreenItems.ToList();
                if (afterItems.Count != originalItems.Count + created.Count)
                {
                    throw new InvalidOperationException($"Object count mismatch after protected fill creation: expected {originalItems.Count + created.Count}, actual {afterItems.Count}.");
                }
                if (!afterItems.Take(originalItems.Count).SequenceEqual(originalItems))
                {
                    throw new InvalidOperationException("The original screen-item order or identities changed while creating protected fills.");
                }
                if (!afterItems.Skip(originalItems.Count).SequenceEqual(created))
                {
                    throw new InvalidOperationException("The created fills and protective line overlays are not in the requested order.");
                }
                if (created.OfType<HmiPolygon>().Any(polygon => polygon.BorderWidth != 0 || polygon.BackFillPattern != global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern.Solid))
                {
                    throw new InvalidOperationException("One or more created polygons failed borderless solid-fill verification.");
                }
                if (makeAllPolygonsBorderless && screen.ScreenItems.OfType<HmiPolygon>().Any(polygon => polygon.BorderWidth != 0))
                {
                    throw new InvalidOperationException("One or more screen polygons still has a visible border.");
                }

                result.SucceededCount = result.Items.Count;
                result.FailedCount = 0;
                return result;
            }
            catch
            {
                foreach (var pair in originalPolygonWidths)
                {
                    try { pair.Key.BorderWidth = pair.Value; } catch { }
                }
                foreach (var item in created.AsEnumerable().Reverse())
                {
                    try { item.Delete(); } catch { }
                }
                throw;
            }
        }

        public UnifiedShapeBatchResult RepairPolygonGeometry(
            string hmiDeviceName,
            string screenName,
            int expectedScreenObjectCount,
            IReadOnlyList<UnifiedShapeSpec> polygons)
        {
            if (polygons == null) throw new ArgumentNullException(nameof(polygons));
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }
            var screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Screen '{screenName}' was not found on '{hmiDeviceName}'.");
            if (screen.ScreenItems.Count != expectedScreenObjectCount)
            {
                throw new InvalidOperationException(
                    $"Screen '{screenName}' contains {screen.ScreenItems.Count} objects, not the guarded expected count {expectedScreenObjectCount}; no object was changed.");
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targets = new List<(HmiPolygon Polygon, UnifiedShapeSpec Spec)>();
            foreach (var spec in polygons)
            {
                if (!string.Equals(spec.Type, "Polygon", StringComparison.Ordinal) || spec.Points == null || spec.Points.Count < 3)
                {
                    throw new ArgumentException($"Geometry repair requires a Polygon spec with at least three points for '{spec.Name}'.", nameof(polygons));
                }
                if (string.IsNullOrWhiteSpace(spec.Name) || !names.Add(spec.Name))
                {
                    throw new ArgumentException($"Geometry repair names must be unique and non-empty; duplicate '{spec.Name}'.", nameof(polygons));
                }
                var polygon = screen.ScreenItems.Find(spec.Name) as HmiPolygon
                    ?? throw new InvalidOperationException($"Required target polygon '{spec.Name}' was not found; no object was changed.");
                targets.Add((polygon, spec));
            }

            var originalItems = screen.ScreenItems.ToList();
            var snapshots = targets.ToDictionary(
                target => target.Polygon,
                target => PolygonGeometrySnapshot.Capture(target.Polygon));
            var changed = new List<HmiPolygon>();
            var result = new UnifiedShapeBatchResult
            {
                HmiDeviceName = hmiDeviceName,
                ScreenName = screenName,
                RequestedCount = targets.Count
            };

            try
            {
                foreach (var target in targets)
                {
                    changed.Add(target.Polygon);
                    ApplyExactPolygonGeometry(target.Polygon, target.Spec.Points!);
                    if (!MatchesGeometry(target.Polygon, target.Spec.Points!))
                    {
                        throw new InvalidOperationException(
                            $"TIA did not retain the requested exact vertices for polygon '{target.Polygon.Name}'. " +
                            $"Bounds={target.Polygon.Left},{target.Polygon.Top},{target.Polygon.Width},{target.Polygon.Height}; " +
                            $"actual=[{string.Join(";", AbsolutePolygonPointKeys(target.Polygon))}].");
                    }
                    result.Items.Add(new UnifiedShapeItemResult { Name = target.Polygon.Name, Type = "Polygon", Success = true });
                    if (changed.Count % 10 == 0 || changed.Count == targets.Count)
                    {
                        logger?.LogInformation("Polygon geometry repair progress for {ScreenName}: {ProcessedCount}/{RequestedCount}", screenName, changed.Count, targets.Count);
                    }
                }

                if (screen.ScreenItems.Count != expectedScreenObjectCount || !screen.ScreenItems.SequenceEqual(originalItems))
                {
                    throw new InvalidOperationException("Screen object membership or order changed during polygon geometry repair.");
                }
                result.SucceededCount = result.Items.Count;
                result.FailedCount = 0;
                return result;
            }
            catch
            {
                foreach (var polygon in changed.AsEnumerable().Reverse())
                {
                    try { snapshots[polygon].Restore(polygon); } catch { }
                }
                throw;
            }
        }

        private static void ApplyExactPolygonGeometry(HmiPolygon polygon, IReadOnlyList<UnifiedShapePoint> absolutePoints)
        {
            int left = absolutePoints.Min(point => point.X);
            int top = absolutePoints.Min(point => point.Y);
            uint width = (uint)Math.Max(1, absolutePoints.Max(point => point.X) - left);
            uint height = (uint)Math.Max(1, absolutePoints.Max(point => point.Y) - top);
            polygon.Left = left;
            polygon.Top = top;
            polygon.Width = width;
            polygon.Height = height;
            SetLocalPolygonPoints(
                polygon,
                absolutePoints.Select(point => new UnifiedShapePoint { X = point.X - left, Y = point.Y - top }).ToList());
            polygon.Left = left;
            polygon.Top = top;
            polygon.Width = width;
            polygon.Height = height;
        }

        private static void SetLocalPolygonPoints(
            HmiPolygon polygon,
            IReadOnlyList<UnifiedShapePoint> localPoints)
        {
            // V21 can keep deleted guard points alive. Reuse native slots and
            // collapse any spare slots onto the final vertex, as in creation.
            var slots = polygon.Points.ToList();
            for (int i = slots.Count; i < localPoints.Count; i++)
                slots.Add(polygon.Points.Create(localPoints[i].X, localPoints[i].Y));
            for (int i = slots.Count - 1; i >= 0; i--)
            {
                var vertex = localPoints[Math.Min(i, localPoints.Count - 1)];
                slots[i].X = vertex.X;
                slots[i].Y = vertex.Y;
            }
        }

        private static bool MatchesGeometry(HmiPolygon polygon, IReadOnlyList<UnifiedShapePoint> requested)
        {
            var actual = AbsolutePolygonPointKeys(polygon).ToArray();
            return actual.Length >= requested.Count &&
                actual.Take(requested.Count).SequenceEqual(requested.Select(PointKey)) &&
                actual.Skip(requested.Count).All(key => key == PointKey(requested[requested.Count - 1]));
        }

        private static string PointKey(UnifiedShapePoint point) => $"{point.X},{point.Y}";

        private static IEnumerable<string> AbsolutePolygonPointKeys(HmiPolygon polygon)
        {
            int left = polygon.Left, top = polygon.Top;
            return polygon.Points.Select(point => $"{left + point.X},{top + point.Y}");
        }

        private sealed class PolygonGeometrySnapshot
        {
            public int Left { get; set; }
            public int Top { get; set; }
            public uint Width { get; set; }
            public uint Height { get; set; }
            public List<UnifiedShapePoint> LocalPoints { get; set; } = new List<UnifiedShapePoint>();

            public static PolygonGeometrySnapshot Capture(HmiPolygon polygon)
            {
                return new PolygonGeometrySnapshot
                {
                    Left = polygon.Left,
                    Top = polygon.Top,
                    Width = polygon.Width,
                    Height = polygon.Height,
                    LocalPoints = polygon.Points.Select(point => new UnifiedShapePoint { X = point.X, Y = point.Y }).ToList()
                };
            }

            public void Restore(HmiPolygon polygon)
            {
                polygon.Left = Left;
                polygon.Top = Top;
                polygon.Width = Width;
                polygon.Height = Height;
                SetLocalPolygonPoints(polygon, LocalPoints);
                polygon.Left = Left;
                polygon.Top = Top;
                polygon.Width = Width;
                polygon.Height = Height;
            }
        }

        public UnifiedScreenCloneResult CloneScreenWithGradient(
            string hmiDeviceName,
            string sourceScreenName,
            string targetScreenName,
            string backColor,
            string alternateBackColor,
            string backFillPattern)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(sourceScreenName)) throw new ArgumentException("An exact source screen name is required.", nameof(sourceScreenName));
            if (string.IsNullOrWhiteSpace(targetScreenName)) throw new ArgumentException("An exact target screen name is required.", nameof(targetScreenName));
            if (string.Equals(sourceScreenName, targetScreenName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The target screen name must differ from the source screen name.", nameof(targetScreenName));
            }

            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var source = software.Screens.Find(sourceScreenName)
                ?? throw new InvalidOperationException($"Source screen '{sourceScreenName}' was not found on '{hmiDeviceName}'.");
            if (software.Screens.Find(targetScreenName) != null)
            {
                throw new InvalidOperationException($"Target screen '{targetScreenName}' already exists; no object was changed.");
            }

            var sourceItems = source.ScreenItems.ToList();
            var unsupported = sourceItems
                .Where(item => item is not HmiPolygon && item is not HmiPolyline && item is not HmiCircle)
                .Select(item => $"{item.Name} ({item.GetType().Name})")
                .Take(10)
                .ToList();
            if (unsupported.Count > 0)
            {
                throw new NotSupportedException(
                    $"The source screen contains unsupported object type(s): {string.Join(", ", unsupported)}. " +
                    "The target screen was not created.");
            }

            var dynamicItems = sourceItems
                .Where(item => item.Dynamizations.Count > 0 || item.PropertyEventHandlers.Count > 0)
                .Select(item => item.Name)
                .Take(10)
                .ToList();
            if (dynamicItems.Count > 0 || source.EventHandlers.Count > 0 || source.PropertyEventHandlers.Count > 0)
            {
                throw new NotSupportedException(
                    $"The source screen contains dynamizations or event handlers that this exact static clone does not copy: {string.Join(", ", dynamicItems)}. " +
                    "The target screen was not created.");
            }

            var gradientPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(backFillPattern, "background fill pattern");
            if (!gradientPattern.ToString().StartsWith("Gradient", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Background fill pattern '{backFillPattern}' is not a gradient.", nameof(backFillPattern));
            }

            Color parsedBackColor = ParseColor(backColor);
            Color parsedAlternateBackColor = ParseColor(alternateBackColor);
            HmiScreen? target = null;
            try
            {
                target = software.Screens.Create(targetScreenName);
                CopyScreenPropertiesExceptBackground(source, target);

                int copied = 0;
                foreach (var sourceItem in sourceItems)
                {
                    CloneSupportedItem(target, sourceItem);
                    copied++;
                    if (copied % 50 == 0 || copied == sourceItems.Count)
                    {
                        logger?.LogInformation(
                            "Unified screen clone progress {SourceScreen}->{TargetScreen}: {CopiedCount}/{RequestedCount}",
                            sourceScreenName,
                            targetScreenName,
                            copied,
                            sourceItems.Count);
                    }
                }

                target.BackColor = parsedBackColor;
                target.AlternateBackColor = parsedAlternateBackColor;
                target.BackFillPattern = gradientPattern;
                target.BackgroundFillMode = global::Siemens.Engineering.HmiUnified.UI.Enum.HmiBackgroundFillMode.Screen;

                var mismatches = CompareStaticNativeScreens(source, target);
                if (mismatches.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Clone verification found {mismatches.Count} difference(s): {string.Join(" | ", mismatches.Take(10))}");
                }

                var targetItems = target.ScreenItems.ToList();
                return new UnifiedScreenCloneResult
                {
                    HmiDeviceName = hmiDeviceName,
                    SourceScreenName = sourceScreenName,
                    TargetScreenName = targetScreenName,
                    Width = target.Width,
                    Height = target.Height,
                    SourceObjectCount = sourceItems.Count,
                    TargetObjectCount = targetItems.Count,
                    PolygonCount = targetItems.Count(item => item is HmiPolygon),
                    PolylineCount = targetItems.Count(item => item is HmiPolyline),
                    CircleCount = targetItems.Count(item => item is HmiCircle),
                    BackColor = ColorTranslator.ToHtml(target.BackColor),
                    AlternateBackColor = ColorTranslator.ToHtml(target.AlternateBackColor),
                    BackFillPattern = target.BackFillPattern.ToString(),
                    VerificationMismatchCount = 0
                };
            }
            catch
            {
                if (target != null)
                {
                    try
                    {
                        target.Delete();
                    }
                    catch (Exception cleanupException)
                    {
                        logger?.LogError(cleanupException, "Failed to roll back target Unified screen {TargetScreen}", targetScreenName);
                    }
                }
                throw;
            }
        }

        public UnifiedPolygonGradientResult ApplyPolygonGradient(
            string hmiDeviceName,
            string screenName,
            string paletteSourceScreenName,
            string polygonNamePrefix,
            int expectedPolygonCount,
            string lightColor,
            string darkColor,
            double effectStrength,
            string fillPattern)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(screenName)) throw new ArgumentException("An exact target screen name is required.", nameof(screenName));
            if (string.IsNullOrWhiteSpace(paletteSourceScreenName)) throw new ArgumentException("An exact palette source screen name is required.", nameof(paletteSourceScreenName));
            if (string.Equals(screenName, paletteSourceScreenName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The palette source must differ from the target screen.", nameof(paletteSourceScreenName));
            }
            if (string.IsNullOrWhiteSpace(polygonNamePrefix)) throw new ArgumentException("A non-empty polygon name prefix is required.", nameof(polygonNamePrefix));
            if (expectedPolygonCount <= 0) throw new ArgumentOutOfRangeException(nameof(expectedPolygonCount), "The expected polygon count must be positive.");
            if (effectStrength < 0.0 || effectStrength > 1.0) throw new ArgumentOutOfRangeException(nameof(effectStrength), "Effect strength must be between 0 and 1.");

            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Target screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var paletteSource = software.Screens.Find(paletteSourceScreenName)
                ?? throw new InvalidOperationException($"Palette source screen '{paletteSourceScreenName}' was not found on '{hmiDeviceName}'.");

            var targetItems = screen.ScreenItems.ToList();
            var prefixMatches = targetItems
                .Where(item => item.Name.StartsWith(polygonNamePrefix, StringComparison.Ordinal))
                .ToList();
            var nonPolygons = prefixMatches
                .Where(item => item is not HmiPolygon)
                .Select(item => $"{item.Name} ({item.GetType().Name})")
                .Take(10)
                .ToList();
            if (nonPolygons.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Prefix '{polygonNamePrefix}' also matches non-polygon object(s): {string.Join(", ", nonPolygons)}. No object was changed.");
            }

            var targetPolygons = prefixMatches.Cast<HmiPolygon>().ToList();
            if (targetPolygons.Count != expectedPolygonCount)
            {
                throw new InvalidOperationException(
                    $"Prefix '{polygonNamePrefix}' matched {targetPolygons.Count} polygons, but {expectedPolygonCount} were expected. No object was changed.");
            }

            var dynamicTargets = targetPolygons
                .Where(item => item.Dynamizations.Count > 0 || item.PropertyEventHandlers.Count > 0)
                .Select(item => item.Name)
                .Take(10)
                .ToList();
            if (dynamicTargets.Count > 0 || screen.EventHandlers.Count > 0 || screen.PropertyEventHandlers.Count > 0)
            {
                throw new NotSupportedException(
                    $"The target screen contains dynamics or events that make a static restyle unsafe: {string.Join(", ", dynamicTargets)}. No object was changed.");
            }

            var sourceItemsByName = paletteSource.ScreenItems.ToList()
                .ToDictionary(item => item.Name, StringComparer.Ordinal);
            var sourcePolygons = new Dictionary<string, HmiPolygon>(StringComparer.Ordinal);
            foreach (var targetPolygon in targetPolygons)
            {
                if (!sourceItemsByName.TryGetValue(targetPolygon.Name, out var sourceItem) || sourceItem is not HmiPolygon sourcePolygon)
                {
                    throw new InvalidOperationException(
                        $"Palette source '{paletteSourceScreenName}' does not contain matching polygon '{targetPolygon.Name}'. No object was changed.");
                }

                if (!string.Equals(
                    BuildRestyleInvariantFingerprint(targetPolygon, omitFillStyle: true),
                    BuildRestyleInvariantFingerprint(sourcePolygon, omitFillStyle: true),
                    StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Polygon '{targetPolygon.Name}' differs geometrically or structurally from palette source '{paletteSourceScreenName}'. No object was changed.");
                }
                sourcePolygons.Add(targetPolygon.Name, sourcePolygon);
            }

            var parsedPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(fillPattern, "polygon fill pattern");
            if (!string.Equals(parsedPattern.ToString(), "GradientHorizontal", StringComparison.Ordinal))
            {
                throw new ArgumentException("This operation requires the native GradientHorizontal fill pattern.", nameof(fillPattern));
            }

            Color parsedLightColor = ParseColor(lightColor);
            Color parsedDarkColor = ParseColor(darkColor);
            int gradientStartX = targetPolygons.Min(polygon => polygon.Left);
            int gradientEndX = targetPolygons.Max(polygon => polygon.Left + checked((int)polygon.Width));
            int gradientSpan = Math.Max(1, gradientEndX - gradientStartX);

            var targetNames = new HashSet<string>(targetPolygons.Select(polygon => polygon.Name), StringComparer.Ordinal);
            var beforeFingerprints = targetItems
                .Select(item => BuildRestyleInvariantFingerprint(item, targetNames.Contains(item.Name)))
                .ToList();
            var originalStyles = targetPolygons.ToDictionary(
                polygon => polygon.Name,
                CapturePolygonFillStyle,
                StringComparer.Ordinal);
            var expectedStyles = new Dictionary<string, PolygonFillStyle>(StringComparer.Ordinal);

            try
            {
                int processed = 0;
                foreach (var targetPolygon in targetPolygons)
                {
                    HmiPolygon sourcePolygon = sourcePolygons[targetPolygon.Name];
                    double leftPosition = Clamp01((targetPolygon.Left - gradientStartX) / (double)gradientSpan);
                    double rightPosition = Clamp01((targetPolygon.Left + checked((int)targetPolygon.Width) - gradientStartX) / (double)gradientSpan);
                    Color globalLeft = InterpolateColor(parsedLightColor, parsedDarkColor, leftPosition);
                    Color globalRight = InterpolateColor(parsedLightColor, parsedDarkColor, rightPosition);
                    Color styledLeft = InterpolateColor(sourcePolygon.BackColor, globalLeft, effectStrength);
                    Color styledRight = InterpolateColor(sourcePolygon.BackColor, globalRight, effectStrength);

                    targetPolygon.BackColor = styledLeft;
                    targetPolygon.AlternateBackColor = styledRight;
                    targetPolygon.BackFillPattern = parsedPattern;
                    expectedStyles.Add(
                        targetPolygon.Name,
                        new PolygonFillStyle(styledLeft, styledRight, parsedPattern));

                    processed++;
                    if (processed % 50 == 0 || processed == targetPolygons.Count)
                    {
                        logger?.LogInformation(
                            "Unified polygon gradient progress for {ScreenName}: {ProcessedCount}/{RequestedCount}",
                            screenName,
                            processed,
                            targetPolygons.Count);
                    }
                }

                var mismatches = new List<string>();
                var afterItems = screen.ScreenItems.ToList();
                if (afterItems.Count != targetItems.Count)
                {
                    mismatches.Add($"ObjectCount: before={targetItems.Count}, after={afterItems.Count}");
                }

                int comparisonCount = Math.Min(targetItems.Count, afterItems.Count);
                for (int index = 0; index < comparisonCount; index++)
                {
                    var beforeItem = targetItems[index];
                    var afterItem = afterItems[index];
                    if (!string.Equals(beforeItem.Name, afterItem.Name, StringComparison.Ordinal) || beforeItem.GetType() != afterItem.GetType())
                    {
                        mismatches.Add($"Object[{index}] identity changed.");
                        continue;
                    }

                    string afterFingerprint = BuildRestyleInvariantFingerprint(afterItem, targetNames.Contains(afterItem.Name));
                    if (!string.Equals(beforeFingerprints[index], afterFingerprint, StringComparison.Ordinal))
                    {
                        mismatches.Add($"Object[{index}] '{afterItem.Name}' changed outside the permitted fill style.");
                    }
                }

                foreach (var expected in expectedStyles)
                {
                    if (screen.ScreenItems.Find(expected.Key) is not HmiPolygon polygon)
                    {
                        mismatches.Add($"Restyled polygon '{expected.Key}' is missing.");
                        continue;
                    }
                    if (!expected.Value.EqualsCurrent(polygon))
                    {
                        mismatches.Add($"Restyled polygon '{expected.Key}' does not have the expected gradient style.");
                    }
                }

                if (mismatches.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Gradient verification found {mismatches.Count} difference(s): {string.Join(" | ", mismatches.Take(10))}");
                }

                return new UnifiedPolygonGradientResult
                {
                    HmiDeviceName = hmiDeviceName,
                    ScreenName = screenName,
                    PaletteSourceScreenName = paletteSourceScreenName,
                    PolygonNamePrefix = polygonNamePrefix,
                    ScreenObjectCount = afterItems.Count,
                    RestyledPolygonCount = targetPolygons.Count,
                    UntouchedObjectCount = afterItems.Count - targetPolygons.Count,
                    GradientStartX = gradientStartX,
                    GradientEndX = gradientEndX,
                    LightColor = ColorTranslator.ToHtml(parsedLightColor),
                    DarkColor = ColorTranslator.ToHtml(parsedDarkColor),
                    EffectStrength = effectStrength,
                    FillPattern = parsedPattern.ToString(),
                    VerificationMismatchCount = 0
                };
            }
            catch
            {
                foreach (var targetPolygon in targetPolygons)
                {
                    if (originalStyles.TryGetValue(targetPolygon.Name, out var originalStyle))
                    {
                        originalStyle.ApplyTo(targetPolygon);
                    }
                }
                throw;
            }
        }

        public UnifiedPolygonGradientResult VerifyPolygonGradient(
            string hmiDeviceName,
            string screenName,
            string paletteSourceScreenName,
            string polygonNamePrefix,
            int expectedPolygonCount,
            string lightColor,
            string darkColor,
            double effectStrength,
            string fillPattern)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(screenName)) throw new ArgumentException("An exact target screen name is required.", nameof(screenName));
            if (string.IsNullOrWhiteSpace(paletteSourceScreenName)) throw new ArgumentException("An exact palette source screen name is required.", nameof(paletteSourceScreenName));
            if (string.IsNullOrWhiteSpace(polygonNamePrefix)) throw new ArgumentException("A non-empty polygon name prefix is required.", nameof(polygonNamePrefix));
            if (expectedPolygonCount <= 0) throw new ArgumentOutOfRangeException(nameof(expectedPolygonCount), "The expected polygon count must be positive.");
            if (effectStrength < 0.0 || effectStrength > 1.0) throw new ArgumentOutOfRangeException(nameof(effectStrength), "Effect strength must be between 0 and 1.");

            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Target screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var paletteSource = software.Screens.Find(paletteSourceScreenName)
                ?? throw new InvalidOperationException($"Palette source screen '{paletteSourceScreenName}' was not found on '{hmiDeviceName}'.");
            var parsedPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(fillPattern, "polygon fill pattern");
            Color parsedLightColor = ParseColor(lightColor);
            Color parsedDarkColor = ParseColor(darkColor);

            var targetItems = screen.ScreenItems.ToList();
            var sourceItems = paletteSource.ScreenItems.ToList();
            var targetPolygons = targetItems
                .Where(item => item.Name.StartsWith(polygonNamePrefix, StringComparison.Ordinal))
                .OfType<HmiPolygon>()
                .ToList();
            int gradientStartX = targetPolygons.Count == 0 ? 0 : targetPolygons.Min(polygon => polygon.Left);
            int gradientEndX = targetPolygons.Count == 0 ? 0 : targetPolygons.Max(polygon => polygon.Left + checked((int)polygon.Width));
            int gradientSpan = Math.Max(1, gradientEndX - gradientStartX);
            var targetNames = new HashSet<string>(targetPolygons.Select(polygon => polygon.Name), StringComparer.Ordinal);
            var sourceByName = sourceItems.ToDictionary(item => item.Name, StringComparer.Ordinal);
            var mismatches = new List<string>();

            int rawPrefixMatches = targetItems.Count(item => item.Name.StartsWith(polygonNamePrefix, StringComparison.Ordinal));
            if (rawPrefixMatches != targetPolygons.Count)
            {
                mismatches.Add($"Prefix '{polygonNamePrefix}' matches {rawPrefixMatches - targetPolygons.Count} non-polygon object(s).");
            }
            if (targetPolygons.Count != expectedPolygonCount)
            {
                mismatches.Add($"PolygonCount: expected={expectedPolygonCount}, actual={targetPolygons.Count}");
            }
            if (targetItems.Count != sourceItems.Count)
            {
                mismatches.Add($"ObjectCount: source={sourceItems.Count}, target={targetItems.Count}");
            }
            if (screen.Width != paletteSource.Width || screen.Height != paletteSource.Height)
            {
                mismatches.Add($"ScreenSize: source={paletteSource.Width}x{paletteSource.Height}, target={screen.Width}x{screen.Height}");
            }

            int comparisonCount = Math.Min(sourceItems.Count, targetItems.Count);
            for (int index = 0; index < comparisonCount; index++)
            {
                var sourceItem = sourceItems[index];
                var targetItem = targetItems[index];
                if (!string.Equals(sourceItem.Name, targetItem.Name, StringComparison.Ordinal) || sourceItem.GetType() != targetItem.GetType())
                {
                    mismatches.Add($"Object[{index}] identity/order differs: source='{sourceItem.Name}', target='{targetItem.Name}'.");
                    continue;
                }

                string sourceFingerprint = BuildGeometryFingerprint(sourceItem);
                string targetFingerprint = BuildGeometryFingerprint(targetItem);
                if (!string.Equals(sourceFingerprint, targetFingerprint, StringComparison.Ordinal))
                {
                    mismatches.Add($"Object[{index}] '{targetItem.Name}' differs geometrically from the palette source.");
                }
            }

            foreach (var targetPolygon in targetPolygons)
            {
                if (!sourceByName.TryGetValue(targetPolygon.Name, out var sourceItem) || sourceItem is not HmiPolygon sourcePolygon)
                {
                    mismatches.Add($"Palette source polygon '{targetPolygon.Name}' is missing.");
                    continue;
                }

                double leftPosition = Clamp01((targetPolygon.Left - gradientStartX) / (double)gradientSpan);
                double rightPosition = Clamp01((targetPolygon.Left + checked((int)targetPolygon.Width) - gradientStartX) / (double)gradientSpan);
                Color expectedLeft = InterpolateColor(
                    sourcePolygon.BackColor,
                    InterpolateColor(parsedLightColor, parsedDarkColor, leftPosition),
                    effectStrength);
                Color expectedRight = InterpolateColor(
                    sourcePolygon.BackColor,
                    InterpolateColor(parsedLightColor, parsedDarkColor, rightPosition),
                    effectStrength);
                var expectedStyle = new PolygonFillStyle(expectedLeft, expectedRight, parsedPattern);
                if (!expectedStyle.EqualsCurrent(targetPolygon))
                {
                    mismatches.Add($"Polygon '{targetPolygon.Name}' does not match its calculated silver gradient.");
                }
            }

            return new UnifiedPolygonGradientResult
            {
                HmiDeviceName = hmiDeviceName,
                ScreenName = screenName,
                PaletteSourceScreenName = paletteSourceScreenName,
                PolygonNamePrefix = polygonNamePrefix,
                ScreenObjectCount = targetItems.Count,
                RestyledPolygonCount = targetPolygons.Count,
                UntouchedObjectCount = targetItems.Count - targetPolygons.Count,
                GradientStartX = gradientStartX,
                GradientEndX = gradientEndX,
                LightColor = ColorTranslator.ToHtml(parsedLightColor),
                DarkColor = ColorTranslator.ToHtml(parsedDarkColor),
                EffectStrength = effectStrength,
                FillPattern = parsedPattern.ToString(),
                VerificationMismatchCount = mismatches.Count,
                VerificationMismatches = mismatches.Take(100).ToList()
            };
        }

        public UnifiedUniformFillResult ApplyUniformFill(
            string hmiDeviceName,
            string screenName,
            int expectedScreenObjectCount,
            string fillColor)
        {
            var context = PrepareUniformFill(hmiDeviceName, screenName, expectedScreenObjectCount, fillColor);
            var originalIdentities = context.Items
                .Select(item => item.Name + "|" + item.GetType().FullName)
                .ToList();

            try
            {
                int processed = 0;
                foreach (var target in context.Targets)
                {
                    target.Apply();
                    processed++;
                    if (processed % 50 == 0 || processed == context.Targets.Count)
                    {
                        logger?.LogInformation(
                            "Unified uniform fill progress for {ScreenName}: {ProcessedCount}/{RequestedCount}",
                            screenName,
                            processed,
                            context.Targets.Count);
                    }
                }

                var afterItems = context.Screen.ScreenItems.ToList();
                var mismatches = VerifyUniformFillContext(context, afterItems, originalIdentities);
                if (mismatches.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Uniform fill verification found {mismatches.Count} difference(s): {string.Join(" | ", mismatches.Take(10))}");
                }

                return BuildUniformFillResult(context, mismatches);
            }
            catch
            {
                foreach (var target in context.Targets)
                {
                    target.Rollback();
                }
                throw;
            }
        }

        /// <summary>
        /// Recolour the fills of an existing screen in place, keeping every object's
        /// own BackFillPattern, geometry, name and position in the z-order.
        /// </summary>
        public UnifiedUniformFillResult RecolourFills(
            string hmiDeviceName,
            string screenName,
            int expectedScreenObjectCount,
            string backColor,
            string alternateBackColor,
            string? backFillPattern,
            List<string>? onlyNames,
            string? screenBackColor)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(screenName)) throw new ArgumentException("An exact Unified screen name is required.", nameof(screenName));
            if (expectedScreenObjectCount <= 0) throw new ArgumentOutOfRangeException(nameof(expectedScreenObjectCount), "The expected screen object count must be positive.");

            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Unified screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var items = screen.ScreenItems.ToList();
            if (items.Count != expectedScreenObjectCount)
            {
                throw new InvalidOperationException(
                    $"Screen '{screenName}' contains {items.Count} objects, but {expectedScreenObjectCount} were expected. No object was changed.");
            }

            Color parsedBack = ParseColor(backColor);
            Color parsedAlternate = ParseColor(alternateBackColor);
            // A Solid fill ignores the alternate colour outright, so recolouring alone
            // leaves a flat surface. Setting the pattern is what turns the pair into a
            // gradient; leaving it null keeps whatever each object already had.
            global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern? parsedPattern =
                string.IsNullOrWhiteSpace(backFillPattern)
                    ? (global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern?)null
                    : ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(backFillPattern!, "back fill pattern");
            var wanted = onlyNames != null && onlyNames.Count > 0
                ? new HashSet<string>(onlyNames, StringComparer.Ordinal)
                : null;

            var applied = new List<Action>();
            var undo = new List<Action>();
            var checks = new List<Func<bool>>();
            var changed = new List<string>();
            var skipped = new List<string>();

            foreach (var item in items)
            {
                if (wanted != null && !wanted.Contains(item.Name)) continue;

                Func<Color> getBack;
                Action<Color> setBack;
                Func<Color> getAlt;
                Action<Color> setAlt;
                Func<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern> getPat;
                Action<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern> setPat;

                switch (item)
                {
                    case HmiRectangle r:
                        getBack = () => r.BackColor; setBack = x => r.BackColor = x;
                        getAlt = () => r.AlternateBackColor; setAlt = x => r.AlternateBackColor = x;
                        getPat = () => r.BackFillPattern; setPat = x => r.BackFillPattern = x;
                        break;
                    case HmiCircle c:
                        getBack = () => c.BackColor; setBack = x => c.BackColor = x;
                        getAlt = () => c.AlternateBackColor; setAlt = x => c.AlternateBackColor = x;
                        getPat = () => c.BackFillPattern; setPat = x => c.BackFillPattern = x;
                        break;
                    case HmiEllipse e:
                        getBack = () => e.BackColor; setBack = x => e.BackColor = x;
                        getAlt = () => e.AlternateBackColor; setAlt = x => e.AlternateBackColor = x;
                        getPat = () => e.BackFillPattern; setPat = x => e.BackFillPattern = x;
                        break;
                    case HmiPolygon p:
                        getBack = () => p.BackColor; setBack = x => p.BackColor = x;
                        getAlt = () => p.AlternateBackColor; setAlt = x => p.AlternateBackColor = x;
                        getPat = () => p.BackFillPattern; setPat = x => p.BackFillPattern = x;
                        break;
                    default:
                        skipped.Add(item.Name);
                        continue;
                }

                if (item.Dynamizations.Count > 0 || item.PropertyEventHandlers.Count > 0)
                {
                    throw new NotSupportedException(
                        $"'{item.Name}' carries dynamics or property events that make a static recolour unsafe. No object was changed.");
                }

                Color wasBack = getBack();
                Color wasAlt = getAlt();
                var wasPat = getPat();
                applied.Add(() =>
                {
                    setBack(parsedBack);
                    setAlt(parsedAlternate);
                    if (parsedPattern.HasValue) setPat(parsedPattern.Value);
                });
                undo.Add(() => { setBack(wasBack); setAlt(wasAlt); setPat(wasPat); });
                checks.Add(() => getBack().ToArgb() == parsedBack.ToArgb()
                                 && getAlt().ToArgb() == parsedAlternate.ToArgb()
                                 && (!parsedPattern.HasValue || getPat() == parsedPattern.Value));
                changed.Add(item.Name);
            }

            if (changed.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Screen '{screenName}' has no matching fill-capable object. No object was changed.");
            }

            Color? parsedScreenBack = string.IsNullOrWhiteSpace(screenBackColor)
                ? (Color?)null
                : ParseColor(screenBackColor!);
            Color originalScreenBack = screen.BackColor;

            try
            {
                foreach (var apply in applied) apply();
                if (parsedScreenBack.HasValue)
                {
                    screen.BackColor = parsedScreenBack.Value;
                }

                var after = screen.ScreenItems.ToList();
                if (after.Count != items.Count)
                {
                    throw new InvalidOperationException(
                        $"Screen '{screenName}' changed from {items.Count} to {after.Count} objects during the recolour.");
                }
                for (int index = 0; index < items.Count; index++)
                {
                    if (after[index].Name != items[index].Name)
                    {
                        throw new InvalidOperationException(
                            $"Object order changed at position {index}: expected '{items[index].Name}', found '{after[index].Name}'.");
                    }
                }
                int bad = checks.Count(check => !check());
                if (bad > 0)
                {
                    throw new InvalidOperationException(
                        $"Recolour verification failed for {bad} object(s) on '{screenName}'.");
                }
                if (parsedScreenBack.HasValue && screen.BackColor.ToArgb() != parsedScreenBack.Value.ToArgb())
                {
                    throw new InvalidOperationException(
                        $"Screen background of '{screenName}' did not take the requested colour.");
                }

                logger?.LogInformation(
                    "Unified recolour on {ScreenName}: {ChangedCount} changed, {SkippedCount} untouched",
                    screenName, changed.Count, skipped.Count);

                return new UnifiedUniformFillResult
                {
                    HmiDeviceName = hmiDeviceName,
                    ScreenName = screenName,
                    ScreenObjectCount = items.Count,
                    FillCapableObjectCount = changed.Count,
                    MatchingObjectCount = changed.Count,
                    UntouchedObjectCount = skipped.Count,
                    FillColor = ColorTranslator.ToHtml(parsedBack),
                    FillPattern = parsedPattern.HasValue ? parsedPattern.Value.ToString() : "(cada objeto manteve o seu)",
                    VerificationMismatchCount = 0
                };
            }
            catch
            {
                foreach (var rollback in undo) rollback();
                screen.BackColor = originalScreenBack;
                throw;
            }
        }

        public UnifiedUniformFillResult VerifyUniformFill(
            string hmiDeviceName,
            string screenName,
            int expectedScreenObjectCount,
            string fillColor)
        {
            var context = PrepareUniformFill(hmiDeviceName, screenName, expectedScreenObjectCount, fillColor);
            var identities = context.Items
                .Select(item => item.Name + "|" + item.GetType().FullName)
                .ToList();
            var mismatches = VerifyUniformFillContext(context, context.Screen.ScreenItems.ToList(), identities);
            return BuildUniformFillResult(context, mismatches);
        }

        private UniformFillContext PrepareUniformFill(
            string hmiDeviceName,
            string screenName,
            int expectedScreenObjectCount,
            string fillColor)
        {
            if (string.IsNullOrWhiteSpace(hmiDeviceName)) throw new ArgumentException("An exact Unified HMI device name is required.", nameof(hmiDeviceName));
            if (string.IsNullOrWhiteSpace(screenName)) throw new ArgumentException("An exact Unified screen name is required.", nameof(screenName));
            if (expectedScreenObjectCount <= 0) throw new ArgumentOutOfRangeException(nameof(expectedScreenObjectCount), "The expected screen object count must be positive.");

            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Unified screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var items = screen.ScreenItems.ToList();
            if (items.Count != expectedScreenObjectCount)
            {
                throw new InvalidOperationException(
                    $"Screen '{screenName}' contains {items.Count} objects, but {expectedScreenObjectCount} were expected. No object was changed.");
            }

            Color parsedColor = ParseColor(fillColor);
            var solidPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>("Solid", "fill pattern");
            var targets = items
                .Select(item => CreateUniformFillTarget(item, parsedColor, solidPattern))
                .Where(target => target != null)
                .Cast<UniformFillTarget>()
                .ToList();
            if (targets.Count == 0)
            {
                throw new InvalidOperationException($"Screen '{screenName}' has no supported fill-capable objects. No object was changed.");
            }

            var dynamicTargets = targets
                .Where(target => target.Source.Dynamizations.Count > 0 || target.Source.PropertyEventHandlers.Count > 0)
                .Select(target => target.Name)
                .Take(10)
                .ToList();
            if (dynamicTargets.Count > 0)
            {
                throw new NotSupportedException(
                    $"Fill-capable objects contain dynamics or property events that make a static fill unsafe: {string.Join(", ", dynamicTargets)}. No object was changed.");
            }

            var targetNames = new HashSet<string>(targets.Select(target => target.Name), StringComparer.Ordinal);
            return new UniformFillContext
            {
                HmiDeviceName = hmiDeviceName,
                ScreenName = screenName,
                Screen = screen,
                Items = items,
                Targets = targets,
                FillColor = parsedColor,
                FillPattern = solidPattern,
                FilledTypeCounts = targets
                    .GroupBy(target => target.TypeName, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal),
                UntouchedTypeCounts = items
                    .Where(item => !targetNames.Contains(item.Name))
                    .GroupBy(item => item.GetType().Name, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal)
            };
        }

        private static UniformFillTarget? CreateUniformFillTarget(
            HmiScreenItemBase item,
            Color fillColor,
            global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern fillPattern)
        {
            switch (item)
            {
                case HmiRectangle rectangle:
                    return CreateSurfaceFillTarget(
                        rectangle,
                        () => rectangle.BackColor,
                        value => rectangle.BackColor = value,
                        () => rectangle.AlternateBackColor,
                        value => rectangle.AlternateBackColor = value,
                        () => rectangle.BackFillPattern,
                        value => rectangle.BackFillPattern = value,
                        fillColor,
                        fillPattern);
                case HmiCircle circle:
                    return CreateSurfaceFillTarget(
                        circle,
                        () => circle.BackColor,
                        value => circle.BackColor = value,
                        () => circle.AlternateBackColor,
                        value => circle.AlternateBackColor = value,
                        () => circle.BackFillPattern,
                        value => circle.BackFillPattern = value,
                        fillColor,
                        fillPattern);
                case HmiEllipse ellipse:
                    return CreateSurfaceFillTarget(
                        ellipse,
                        () => ellipse.BackColor,
                        value => ellipse.BackColor = value,
                        () => ellipse.AlternateBackColor,
                        value => ellipse.AlternateBackColor = value,
                        () => ellipse.BackFillPattern,
                        value => ellipse.BackFillPattern = value,
                        fillColor,
                        fillPattern);
                case HmiPolygon polygon:
                    return CreateSurfaceFillTarget(
                        polygon,
                        () => polygon.BackColor,
                        value => polygon.BackColor = value,
                        () => polygon.AlternateBackColor,
                        value => polygon.AlternateBackColor = value,
                        () => polygon.BackFillPattern,
                        value => polygon.BackFillPattern = value,
                        fillColor,
                        fillPattern);
                case global::Siemens.Engineering.HmiUnified.UI.Widgets.HmiIOField ioField:
                    {
                        Color originalBackColor = ioField.BackColor;
                        return new UniformFillTarget
                        {
                            Name = ioField.Name,
                            TypeName = ioField.GetType().Name,
                            Source = ioField,
                            Apply = () => ioField.BackColor = fillColor,
                            Rollback = () => ioField.BackColor = originalBackColor,
                            Matches = () => ioField.BackColor.ToArgb() == fillColor.ToArgb()
                        };
                    }
                default:
                    return null;
            }
        }

        private static UniformFillTarget CreateSurfaceFillTarget(
            HmiScreenItemBase item,
            Func<Color> getBackColor,
            Action<Color> setBackColor,
            Func<Color> getAlternateBackColor,
            Action<Color> setAlternateBackColor,
            Func<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern> getFillPattern,
            Action<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern> setFillPattern,
            Color fillColor,
            global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern fillPattern)
        {
            Color originalBackColor = getBackColor();
            Color originalAlternateBackColor = getAlternateBackColor();
            var originalFillPattern = getFillPattern();
            return new UniformFillTarget
            {
                Name = item.Name,
                TypeName = item.GetType().Name,
                Source = item,
                Apply = () =>
                {
                    setBackColor(fillColor);
                    setAlternateBackColor(fillColor);
                    setFillPattern(fillPattern);
                },
                Rollback = () =>
                {
                    setBackColor(originalBackColor);
                    setAlternateBackColor(originalAlternateBackColor);
                    setFillPattern(originalFillPattern);
                },
                Matches = () =>
                    getBackColor().ToArgb() == fillColor.ToArgb()
                    && getAlternateBackColor().ToArgb() == fillColor.ToArgb()
                    && getFillPattern().Equals(fillPattern)
            };
        }

        private static List<string> VerifyUniformFillContext(
            UniformFillContext context,
            IReadOnlyList<HmiScreenItemBase> currentItems,
            IReadOnlyList<string> expectedIdentities)
        {
            var mismatches = new List<string>();
            if (currentItems.Count != expectedIdentities.Count)
            {
                mismatches.Add($"ObjectCount: expected={expectedIdentities.Count}, actual={currentItems.Count}");
            }

            int identityCount = Math.Min(currentItems.Count, expectedIdentities.Count);
            for (int index = 0; index < identityCount; index++)
            {
                string actualIdentity = currentItems[index].Name + "|" + currentItems[index].GetType().FullName;
                if (!string.Equals(expectedIdentities[index], actualIdentity, StringComparison.Ordinal))
                {
                    mismatches.Add($"Object[{index}] identity changed.");
                }
            }

            foreach (var target in context.Targets)
            {
                if (!target.Matches())
                {
                    mismatches.Add($"Object '{target.Name}' ({target.TypeName}) does not have the expected solid fill.");
                }
            }
            return mismatches;
        }

        private static UnifiedUniformFillResult BuildUniformFillResult(
            UniformFillContext context,
            IReadOnlyList<string> mismatches)
        {
            int matching = context.Targets.Count(target => target.Matches());
            return new UnifiedUniformFillResult
            {
                HmiDeviceName = context.HmiDeviceName,
                ScreenName = context.ScreenName,
                FillColor = ColorTranslator.ToHtml(context.FillColor),
                FillPattern = context.FillPattern.ToString(),
                ScreenObjectCount = context.Items.Count,
                FillCapableObjectCount = context.Targets.Count,
                MatchingObjectCount = matching,
                UntouchedObjectCount = context.Items.Count - context.Targets.Count,
                FilledTypeCounts = context.FilledTypeCounts,
                UntouchedTypeCounts = context.UntouchedTypeCounts,
                VerificationMismatchCount = mismatches.Count,
                VerificationMismatches = mismatches.Take(100).ToList()
            };
        }

        private sealed class UniformFillContext
        {
            public string HmiDeviceName { get; set; } = string.Empty;
            public string ScreenName { get; set; } = string.Empty;
            public HmiScreen Screen { get; set; } = null!;
            public List<HmiScreenItemBase> Items { get; set; } = new List<HmiScreenItemBase>();
            public List<UniformFillTarget> Targets { get; set; } = new List<UniformFillTarget>();
            public Color FillColor { get; set; }
            public global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern FillPattern { get; set; }
            public Dictionary<string, int> FilledTypeCounts { get; set; } = new Dictionary<string, int>();
            public Dictionary<string, int> UntouchedTypeCounts { get; set; } = new Dictionary<string, int>();
        }

        private sealed class UniformFillTarget
        {
            public string Name { get; set; } = string.Empty;
            public string TypeName { get; set; } = string.Empty;
            public HmiScreenItemBase Source { get; set; } = null!;
            public Action Apply { get; set; } = null!;
            public Action Rollback { get; set; } = null!;
            public Func<bool> Matches { get; set; } = null!;
        }

        public UnifiedShapeBatchResult DeleteShapes(string hmiDeviceName, string screenName, IReadOnlyList<string> names)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName) ?? throw new InvalidOperationException($"Screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var result = new UnifiedShapeBatchResult { HmiDeviceName = hmiDeviceName, ScreenName = screenName, RequestedCount = names.Count };

            foreach (var name in names)
            {
                var itemResult = new UnifiedShapeItemResult { Name = name, Type = "Delete" };
                try
                {
                    var item = screen.ScreenItems.Find(name) ?? throw new InvalidOperationException("Item not found.");
                    item.Delete();
                    itemResult.Success = true;
                }
                catch (Exception ex)
                {
                    itemResult.Success = false;
                    itemResult.Error = ex.Message;
                }

                result.Items.Add(itemResult);
            }

            result.SucceededCount = result.Items.Count(i => i.Success);
            result.FailedCount = result.Items.Count(i => !i.Success);
            return result;
        }

        public UnifiedTagBatchResult CreateTags(string hmiDeviceName, IReadOnlyList<UnifiedTagSpec> tags)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            if (tags == null) throw new ArgumentNullException(nameof(tags));
            var duplicateNames = tags
                .GroupBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToList();
            if (duplicateNames.Count > 0)
            {
                throw new ArgumentException($"Duplicate HMI tag names in batch: {string.Join(", ", duplicateNames)}", nameof(tags));
            }

            var snapshots = new Dictionary<string, UnifiedTagSnapshot>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in tags)
            {
                if (string.IsNullOrWhiteSpace(spec.Name)) throw new ArgumentException("Every HMI tag requires a name.", nameof(tags));
                HmiTag? existing = software.Tags.Find(spec.Name);
                if (existing == null && spec.MustExist)
                {
                    throw new InvalidOperationException($"HMI tag '{spec.Name}' must already exist but was not found.");
                }
                snapshots[spec.Name] = UnifiedTagSnapshot.Capture(existing);
            }

            var result = new UnifiedTagBatchResult { HmiDeviceName = hmiDeviceName, RequestedCount = tags.Count };

            foreach (var spec in tags)
            {
                var itemResult = new UnifiedShapeItemResult { Name = spec.Name, Type = "Tag" };
                try
                {
                    HmiTag? found = software.Tags.Find(spec.Name);
                    // A tag cannot change table (TagTableName is read-only): recreate it
                    // there with the same name, so references by name stay valid.
                    if (found != null && !string.IsNullOrWhiteSpace(spec.TagTable)
                        && !string.Equals(found.TagTableName, spec.TagTable, StringComparison.OrdinalIgnoreCase))
                    {
                        found.Delete();
                        found = null;
                    }
                    HmiTag tag = found ?? (string.IsNullOrWhiteSpace(spec.TagTable)
                        ? software.Tags.Create(spec.Name)
                        : software.Tags.Create(spec.Name, spec.TagTable));
                    if (!string.IsNullOrWhiteSpace(spec.Connection)) tag.Connection = spec.Connection;
                    tag.DataType = spec.DataType;
                    if (!string.IsNullOrWhiteSpace(spec.PlcTag)) tag.PlcTag = spec.PlcTag;
                    if (!string.IsNullOrWhiteSpace(spec.AccessMode))
                    {
                        if (!Enum.TryParse(spec.AccessMode, true, out HmiAccessMode accessMode))
                        {
                            throw new ArgumentException($"Unsupported HMI access mode '{spec.AccessMode}'.");
                        }
                        if (tag.AccessMode != accessMode) tag.AccessMode = accessMode;
                    }
                    if (!string.IsNullOrWhiteSpace(spec.Address)) tag.Address = spec.Address;
                    if (!string.IsNullOrWhiteSpace(spec.AcquisitionCycle)) tag.AcquisitionCycle = spec.AcquisitionCycle;
                    if (spec.BoolValue.HasValue) tag.InitialValue = spec.BoolValue.Value ? 1 : 0;
                    else if (spec.IntValue.HasValue) tag.InitialValue = spec.IntValue.Value;
                    else if (!string.IsNullOrWhiteSpace(spec.Connection)
                        && string.Equals(spec.DataType, "Bool", StringComparison.OrdinalIgnoreCase))
                    {
                        tag.InitialValue = 0;
                    }

                    var validationErrors = GetValidationErrors(tag.Validate());
                    if (validationErrors.Count > 0)
                    {
                        throw new InvalidOperationException($"Tag validation failed: {string.Join(" | ", validationErrors)}");
                    }
                    itemResult.Success = true;
                }
                catch (Exception ex)
                {
                    RestoreTag(software, spec.Name, snapshots[spec.Name]);
                    itemResult.Success = false;
                    itemResult.Error = ex.Message;
                    logger?.LogWarning(ex, "Failed to create Unified tag {Name}", spec.Name);
                }

                result.Items.Add(itemResult);
            }

            if (result.Items.Any(item => !item.Success))
            {
                foreach (var item in result.Items.Where(item => item.Success))
                {
                    RestoreTag(software, item.Name, snapshots[item.Name]);
                    item.Success = false;
                    item.Error = "Rolled back because another tag in the batch failed validation.";
                }
            }

            result.SucceededCount = result.Items.Count(i => i.Success);
            result.FailedCount = result.Items.Count(i => !i.Success);
            return result;
        }

        private sealed class UnifiedTagSnapshot
        {
            public bool Exists { get; private set; }
            public string Connection { get; private set; } = string.Empty;
            public string DataType { get; private set; } = string.Empty;
            public string PlcTag { get; private set; } = string.Empty;
            public string Address { get; private set; } = string.Empty;
            public HmiAccessMode AccessMode { get; private set; }
            public string AcquisitionCycle { get; private set; } = string.Empty;
            public object? InitialValue { get; private set; }

            public static UnifiedTagSnapshot Capture(HmiTag? tag)
            {
                if (tag == null) return new UnifiedTagSnapshot();
                return new UnifiedTagSnapshot
                {
                    Exists = true,
                    Connection = tag.Connection,
                    DataType = tag.DataType,
                    PlcTag = tag.PlcTag,
                    Address = tag.Address,
                    AccessMode = tag.AccessMode,
                    AcquisitionCycle = tag.AcquisitionCycle,
                    InitialValue = tag.InitialValue
                };
            }
        }

        private static void RestoreTag(HmiSoftware software, string name, UnifiedTagSnapshot snapshot)
        {
            HmiTag? tag = software.Tags.Find(name);
            if (!snapshot.Exists)
            {
                tag?.Delete();
                return;
            }
            if (tag == null) throw new InvalidOperationException($"Cannot restore deleted HMI tag '{name}'.");

            tag.Connection = snapshot.Connection;
            tag.DataType = snapshot.DataType;
            tag.PlcTag = snapshot.PlcTag;
            if (tag.AccessMode != snapshot.AccessMode) tag.AccessMode = snapshot.AccessMode;
            if (!string.Equals(tag.Address, snapshot.Address, StringComparison.Ordinal)) tag.Address = snapshot.Address;
            if (!string.Equals(tag.AcquisitionCycle, snapshot.AcquisitionCycle, StringComparison.Ordinal))
            {
                tag.AcquisitionCycle = snapshot.AcquisitionCycle;
            }
            tag.InitialValue = snapshot.InitialValue;
        }

        public IReadOnlyList<string> ListTagTables(string hmiDeviceName)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }
            var result = new List<string>();
            foreach (var table in software.TagTables) result.Add("table: " + table.Name);
            void Walk(HmiTagTableGroupComposition groups, string prefix)
            {
                foreach (var group in groups)
                {
                    foreach (var table in group.TagTables) result.Add("table: " + prefix + group.Name + "/" + table.Name);
                    Walk(group.Groups, prefix + group.Name + "/");
                }
            }
            Walk(software.TagTableGroups, "");
            return result;
        }

        public IReadOnlyList<UnifiedTagInfo> ListTags(string hmiDeviceName)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            return software.Tags
                .OrderBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase)
                .Select(tag => new UnifiedTagInfo
                {
                    Name = tag.Name,
                    TagTable = tag.TagTableName,
                    DataType = tag.DataType,
                    HmiDataType = tag.HmiDataType,
                    TagType = tag.TagType.ToString(),
                    Scope = tag.Scope.ToString(),
                    Connection = tag.Connection,
                    PlcName = tag.PlcName,
                    PlcTag = tag.PlcTag,
                    Address = tag.Address,
                    AccessMode = tag.AccessMode.ToString(),
                    AcquisitionMode = tag.AcquisitionMode.ToString(),
                    AcquisitionCycle = tag.AcquisitionCycle,
                    InitialValue = Convert.ToString(tag.InitialValue, CultureInfo.InvariantCulture) ?? string.Empty,
                    ValidationErrors = GetValidationErrors(tag.Validate()),
                    ValidationWarnings = GetValidationWarnings(tag.Validate())
                })
                .ToList();
        }

        public IReadOnlyList<UnifiedConnectionInfo> ListConnections(string hmiDeviceName)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            return software.Connections
                .OrderBy(connection => connection.Name, StringComparer.OrdinalIgnoreCase)
                .Select(connection => new UnifiedConnectionInfo
                {
                    Name = connection.Name,
                    CommunicationDriver = connection.CommunicationDriver,
                    InitialAddress = connection.InitialAddress,
                    Node = connection.Node,
                    Partner = connection.Partner,
                    Station = connection.Station,
                    DisabledAtStartup = connection.DisabledAtStartup,
                    DriverProperties = connection.DriverProperties
                        .Select(property => $"{property.PropertyName}={property.Value} ({property.Info})")
                        .ToList(),
                    ValidationErrors = GetValidationErrors(connection.Validate()),
                    ValidationWarnings = GetValidationWarnings(connection.Validate())
                })
                .ToList();
        }

        public UnifiedScreenDynamicsReport InspectScreenDynamics(string hmiDeviceName, string screenName)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }
            HmiScreen screen = software.Screens.Find(screenName)
                ?? throw new InvalidOperationException($"Unified screen '{screenName}' was not found.");

            var report = new UnifiedScreenDynamicsReport
            {
                HmiDeviceName = hmiDeviceName,
                ScreenName = screenName,
                ScreenObjectCount = screen.ScreenItems.Count
            };
            foreach (HmiScreenItemBase item in screen.ScreenItems)
            {
                foreach (var dynamization in item.Dynamizations)
                {
                    report.TotalDynamizationCount++;
                    if (dynamization is not TagDynamization tagDynamization) continue;
                    report.TagDynamizationCount++;
                    string tagName = tagDynamization.Tag;
                    report.TagReferenceCounts[tagName] = report.TagReferenceCounts.TryGetValue(tagName, out int count) ? count + 1 : 1;
                    if (software.Tags.Find(tagName) == null)
                    {
                        report.MissingTagReferences.Add($"{item.Name}.{tagDynamization.PropertyName} -> {tagName}");
                    }
                }
            }
            return report;
        }

        public UnifiedConnectionWriteResult UpsertConnection(string hmiDeviceName, UnifiedConnectionSpec spec)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            if (string.IsNullOrWhiteSpace(spec.Name)) throw new ArgumentException("A connection name is required.", nameof(spec));
            if (string.IsNullOrWhiteSpace(spec.CommunicationDriver)) throw new ArgumentException("A communication driver is required.", nameof(spec));

            HmiConnection? connection = software.Connections.Find(spec.Name);
            bool created = connection == null;
            string originalDriver = connection?.CommunicationDriver ?? string.Empty;
            string originalAddress = connection?.InitialAddress ?? string.Empty;
            bool originalDisabled = connection?.DisabledAtStartup ?? false;
            connection ??= software.Connections.Create(spec.Name);

            try
            {
                connection.CommunicationDriver = spec.CommunicationDriver;
                if (!string.IsNullOrWhiteSpace(spec.InitialAddress)) connection.InitialAddress = spec.InitialAddress;
                connection.DisabledAtStartup = spec.DisabledAtStartup;

                var info = ToConnectionInfo(connection);
                if (info.ValidationErrors.Count == 0)
                {
                    return new UnifiedConnectionWriteResult
                    {
                        HmiDeviceName = hmiDeviceName,
                        Created = created,
                        Success = true,
                        Connection = info
                    };
                }

                if (created) connection.Delete();
                else
                {
                    connection.CommunicationDriver = originalDriver;
                    connection.InitialAddress = originalAddress;
                    connection.DisabledAtStartup = originalDisabled;
                }

                return new UnifiedConnectionWriteResult
                {
                    HmiDeviceName = hmiDeviceName,
                    Created = created,
                    Success = false,
                    RolledBack = true,
                    Connection = info
                };
            }
            catch
            {
                try
                {
                    if (created) connection.Delete();
                    else
                    {
                        connection.CommunicationDriver = originalDriver;
                        connection.InitialAddress = originalAddress;
                        connection.DisabledAtStartup = originalDisabled;
                    }
                }
                catch (Exception rollbackException)
                {
                    logger?.LogError(rollbackException, "Rollback failed for Unified connection {ConnectionName}", spec.Name);
                }
                throw;
            }
        }

        private static UnifiedConnectionInfo ToConnectionInfo(HmiConnection connection)
        {
            var validation = connection.Validate();
            return new UnifiedConnectionInfo
            {
                Name = connection.Name,
                CommunicationDriver = connection.CommunicationDriver,
                InitialAddress = connection.InitialAddress,
                Node = connection.Node,
                Partner = connection.Partner,
                Station = connection.Station,
                DisabledAtStartup = connection.DisabledAtStartup,
                DriverProperties = connection.DriverProperties
                    .Select(property => $"{property.PropertyName}={property.Value} ({property.Info})")
                    .ToList(),
                ValidationErrors = GetValidationErrors(validation),
                ValidationWarnings = GetValidationWarnings(validation)
            };
        }

        private static List<string> GetValidationErrors(IEnumerable<global::Siemens.Engineering.HmiUnified.Common.HmiValidationResult> validation)
        {
            return validation
                .SelectMany(item => item.Errors.Select(error => $"{item.PropertyName}: {error}"))
                .ToList();
        }

        private static List<string> GetValidationWarnings(IEnumerable<global::Siemens.Engineering.HmiUnified.Common.HmiValidationResult> validation)
        {
            return validation
                .SelectMany(item => item.Warnings.Select(warning => $"{item.PropertyName}: {warning}"))
                .ToList();
        }

        public UnifiedTagBatchResult DeleteTags(string hmiDeviceName, IReadOnlyList<string> names)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var result = new UnifiedTagBatchResult { HmiDeviceName = hmiDeviceName, RequestedCount = names.Count };
            foreach (var name in names)
            {
                var itemResult = new UnifiedShapeItemResult { Name = name, Type = "DeleteTag" };
                try
                {
                    var tag = software.Tags.Find(name) ?? throw new InvalidOperationException("Tag not found.");
                    tag.Delete();
                    itemResult.Success = true;
                }
                catch (Exception ex)
                {
                    itemResult.Success = false;
                    itemResult.Error = ex.Message;
                }
                result.Items.Add(itemResult);
            }
            result.SucceededCount = result.Items.Count(i => i.Success);
            result.FailedCount = result.Items.Count(i => !i.Success);
            return result;
        }

        public bool DeleteScreen(string hmiDeviceName, string screenName)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName) ?? throw new InvalidOperationException($"Screen '{screenName}' was not found.");
            screen.Delete();
            return true;
        }

        public bool DeleteScreenIfExists(string hmiDeviceName, string screenName)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName);
            if (screen == null)
            {
                return false;
            }

            screen.Delete();
            return true;
        }

        public UnifiedShapeBatchResult CreateDynamizations(string hmiDeviceName, string screenName, IReadOnlyList<UnifiedDynamizationSpec> specs)
        {
            if (portal.GetUnifiedSoftware(hmiDeviceName) is not HmiSoftware software)
            {
                throw new InvalidOperationException($"Unified HMI device '{hmiDeviceName}' was not found or is not WinCC Unified software.");
            }

            var screen = software.Screens.Find(screenName) ?? throw new InvalidOperationException($"Screen '{screenName}' was not found on '{hmiDeviceName}'.");
            var result = new UnifiedShapeBatchResult { HmiDeviceName = hmiDeviceName, ScreenName = screenName, RequestedCount = specs.Count };

            foreach (var spec in specs)
            {
                var itemResult = new UnifiedShapeItemResult { Name = spec.ShapeName, Type = "Dynamization:" + spec.PropertyName };
                try
                {
                    var item = screen.ScreenItems.Find(spec.ShapeName) ?? throw new InvalidOperationException("Shape not found.");
                    DynamizationBaseComposition composition = item.Dynamizations;
                    string property = spec.PropertyName;
                    if (!string.IsNullOrEmpty(spec.InterfaceProperty))
                    {
                        var widget = item as HmiCustomWidgetContainer
                            ?? throw new InvalidOperationException("InterfaceProperty requires a custom widget container.");
                        var member = widget.Interface.FirstOrDefault(m => string.Equals(m.PropertyName, spec.InterfaceProperty, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidOperationException($"Interface property '{spec.InterfaceProperty}' not found.");
                        composition = member.Dynamizations;
                        property = member.PropertyName;
                        itemResult.Type = "Dynamization:Interface." + member.PropertyName;
                    }
                    composition.Find(property)?.Delete();
                    if (!string.IsNullOrEmpty(spec.ScriptCode))
                    {
                        var script = composition.Create<ScriptDynamization>(property);
                        script.ScriptCode = spec.ScriptCode;
                        script.Trigger.Type = TriggerType.AutomaticTags;
                        var check = script.SyntaxCheck();
                        var problems = new List<string>();
                        if (check?.Errors != null) foreach (object e in check.Errors) problems.Add("ERR " + e);
                        if (check?.Warnings != null) foreach (object w in check.Warnings) problems.Add("WARN " + w);
                        itemResult.Success = !problems.Any(p => p.StartsWith("ERR", StringComparison.Ordinal));
                        if (problems.Count > 0) itemResult.Error = string.Join(" | ", problems);
                        result.Items.Add(itemResult);
                        continue;
                    }
                    var dyn = composition.Create<TagDynamization>(property);
                    dyn.Tag = spec.TagName;
                    if (spec.ValueToColor.Count > 0)
                    {
                        var entries = dyn.ValueConverter.MappingTable.Entries;
                        foreach (var kv in spec.ValueToColor)
                        {
                            int intValue = (kv.Key == "1" || kv.Key.Equals("true", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
                            var entry = entries.Create<MappingTableEntryRange>();
                            entry.From = intValue;
                            entry.To = intValue;
                            entry.Value = ParseColor(kv.Value);
                        }
                    }
                    itemResult.Success = true;
                }
                catch (Exception ex)
                {
                    itemResult.Success = false;
                    itemResult.Error = ex.Message + (ex.InnerException != null ? " | INNER: " + ex.InnerException.Message : "");
                    logger?.LogWarning(ex, "Failed to create dynamization for {Name}", spec.ShapeName);
                }

                result.Items.Add(itemResult);
            }

            result.SucceededCount = result.Items.Count(i => i.Success);
            result.FailedCount = result.Items.Count(i => !i.Success);
            return result;
        }

        private static void CopyScreenPropertiesExceptBackground(HmiScreen source, HmiScreen target)
        {
            target.Width = source.Width;
            target.Height = source.Height;
            target.Enabled = source.Enabled;
            target.BackGraphic = source.BackGraphic;
            target.BackGraphicStretchMode = source.BackGraphicStretchMode;
            target.HorizontalAlignment = source.HorizontalAlignment;
            target.VerticalAlignment = source.VerticalAlignment;
        }

        private static void CloneSupportedItem(HmiScreen targetScreen, HmiScreenItemBase sourceItem)
        {
            switch (sourceItem)
            {
                case HmiPolyline sourcePolyline:
                    {
                        var spec = new UnifiedShapeSpec
                        {
                            Type = "Polyline",
                            Name = sourcePolyline.Name,
                            Points = sourcePolyline.Points
                                .Select(point => new UnifiedShapePoint
                                {
                                    X = sourcePolyline.Left + point.X,
                                    Y = sourcePolyline.Top + point.Y
                                })
                                .ToList()
                        };
                        CreateOne(targetScreen, spec);
                        var targetPolyline = targetScreen.ScreenItems.Find(sourcePolyline.Name) as HmiPolyline
                            ?? throw new InvalidOperationException($"Cloned polyline '{sourcePolyline.Name}' was not found.");
                        CopySelectedProperties(
                            sourcePolyline,
                            targetPolyline,
                            "Enabled", "Visible", "ShowFocusVisual", "StyleItemClass", "TabIndex",
                            "Authorization", "RequireExplicitUnlock", "Opacity", "RotationAngle",
                            "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                            "LineColor", "AlternateLineColor", "LineWidth", "DashType", "CapType",
                            "JoinType", "StartType", "EndType");
                        break;
                    }
                case HmiPolygon sourcePolygon:
                    {
                        var spec = new UnifiedShapeSpec
                        {
                            Type = "Polygon",
                            Name = sourcePolygon.Name,
                            Points = sourcePolygon.Points
                                .Select(point => new UnifiedShapePoint
                                {
                                    X = sourcePolygon.Left + point.X,
                                    Y = sourcePolygon.Top + point.Y
                                })
                                .ToList()
                        };
                        CreateOne(targetScreen, spec);
                        var targetPolygon = targetScreen.ScreenItems.Find(sourcePolygon.Name) as HmiPolygon
                            ?? throw new InvalidOperationException($"Cloned polygon '{sourcePolygon.Name}' was not found.");
                        CopySelectedProperties(
                            sourcePolygon,
                            targetPolygon,
                            "Enabled", "Visible", "ShowFocusVisual", "StyleItemClass", "TabIndex",
                            "Authorization", "RequireExplicitUnlock", "Opacity", "RotationAngle",
                            "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                            "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor",
                            "AlternateBorderColor", "BorderWidth", "DashType", "JoinType",
                            "FillDirection", "FillLevel", "ShowFillLevel");
                        break;
                    }
                case HmiCircle sourceCircle:
                    {
                        var spec = new UnifiedShapeSpec
                        {
                            Type = "Circle",
                            Name = sourceCircle.Name,
                            CenterX = sourceCircle.CenterX,
                            CenterY = sourceCircle.CenterY,
                            Radius = sourceCircle.Radius
                        };
                        CreateOne(targetScreen, spec);
                        var targetCircle = targetScreen.ScreenItems.Find(sourceCircle.Name) as HmiCircle
                            ?? throw new InvalidOperationException($"Cloned circle '{sourceCircle.Name}' was not found.");
                        CopySelectedProperties(
                            sourceCircle,
                            targetCircle,
                            "Enabled", "Visible", "ShowFocusVisual", "StyleItemClass", "TabIndex",
                            "Authorization", "RequireExplicitUnlock", "Opacity", "RotationAngle",
                            "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                            "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor",
                            "AlternateBorderColor", "BorderWidth", "DashType", "FillDirection",
                            "FillLevel", "ShowFillLevel");
                        break;
                    }
                default:
                    throw new NotSupportedException($"Unsupported clone item '{sourceItem.Name}' ({sourceItem.GetType().Name}).");
            }
        }

        private static void CopySelectedProperties(object source, object target, params string[] propertyNames)
        {
            Type sourceType = source.GetType();
            Type targetType = target.GetType();
            foreach (string propertyName in propertyNames)
            {
                var sourceProperty = sourceType.GetProperty(propertyName);
                var targetProperty = targetType.GetProperty(propertyName);
                if (sourceProperty == null || !sourceProperty.CanRead || targetProperty == null || !targetProperty.CanWrite)
                {
                    throw new InvalidOperationException($"Property '{propertyName}' cannot be copied from {sourceType.Name} to {targetType.Name}.");
                }
                targetProperty.SetValue(target, sourceProperty.GetValue(source));
            }
        }

        private sealed class PolygonFillStyle
        {
            public PolygonFillStyle(
                Color backColor,
                Color alternateBackColor,
                global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern backFillPattern)
            {
                BackColor = backColor;
                AlternateBackColor = alternateBackColor;
                BackFillPattern = backFillPattern;
            }

            public Color BackColor { get; }
            public Color AlternateBackColor { get; }
            public global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern BackFillPattern { get; }

            public void ApplyTo(HmiPolygon polygon)
            {
                polygon.BackColor = BackColor;
                polygon.AlternateBackColor = AlternateBackColor;
                polygon.BackFillPattern = BackFillPattern;
            }

            public bool EqualsCurrent(HmiPolygon polygon)
            {
                return polygon.BackColor.ToArgb() == BackColor.ToArgb()
                    && polygon.AlternateBackColor.ToArgb() == AlternateBackColor.ToArgb()
                    && polygon.BackFillPattern.Equals(BackFillPattern);
            }
        }

        private static PolygonFillStyle CapturePolygonFillStyle(HmiPolygon polygon)
        {
            return new PolygonFillStyle(polygon.BackColor, polygon.AlternateBackColor, polygon.BackFillPattern);
        }

        private static string BuildRestyleInvariantFingerprint(object item, bool omitFillStyle)
        {
            string[] properties;
            if (item is HmiPolyline)
            {
                properties = new[]
                {
                    "Left", "Top", "Width", "Height", "Enabled", "Visible", "ShowFocusVisual",
                    "StyleItemClass", "TabIndex", "Authorization", "RequireExplicitUnlock", "Opacity",
                    "RotationAngle", "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                    "LineColor", "AlternateLineColor", "LineWidth", "DashType", "CapType", "JoinType",
                    "StartType", "EndType"
                };
            }
            else if (item is HmiPolygon)
            {
                properties = new[]
                {
                    "Left", "Top", "Width", "Height", "Enabled", "Visible", "ShowFocusVisual",
                    "StyleItemClass", "TabIndex", "Authorization", "RequireExplicitUnlock", "Opacity",
                    "RotationAngle", "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                    "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor", "AlternateBorderColor",
                    "BorderWidth", "DashType", "JoinType", "FillDirection", "FillLevel", "ShowFillLevel"
                };
                if (omitFillStyle)
                {
                    properties = properties
                        .Where(property => property != "BackColor" && property != "AlternateBackColor" && property != "BackFillPattern")
                        .ToArray();
                }
            }
            else if (item is HmiCircle)
            {
                properties = new[]
                {
                    "CenterX", "CenterY", "Radius", "Enabled", "Visible", "ShowFocusVisual",
                    "StyleItemClass", "TabIndex", "Authorization", "RequireExplicitUnlock", "Opacity",
                    "RotationAngle", "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                    "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor", "AlternateBorderColor",
                    "BorderWidth", "DashType", "FillDirection", "FillLevel", "ShowFillLevel"
                };
            }
            else
            {
                properties = Array.Empty<string>();
            }

            Type itemType = item.GetType();
            var fingerprint = new StringBuilder();
            fingerprint.Append(itemType.FullName).Append('|');
            fingerprint.Append(FormatRestyleValue(itemType.GetProperty("Name")?.GetValue(item))).Append('|');
            foreach (string property in properties)
            {
                fingerprint.Append(property).Append('=');
                fingerprint.Append(FormatRestyleValue(itemType.GetProperty(property)?.GetValue(item))).Append('|');
            }

            if (item is HmiPolyline polyline)
            {
                AppendPointFingerprint(fingerprint, polyline.Points);
            }
            else if (item is HmiPolygon polygon)
            {
                AppendPointFingerprint(fingerprint, polygon.Points);
            }
            return fingerprint.ToString();
        }

        private static string BuildGeometryFingerprint(object item)
        {
            var fingerprint = new StringBuilder();
            fingerprint.Append(item.GetType().FullName).Append('|');
            if (item is HmiPolyline polyline)
            {
                fingerprint.Append(polyline.Name).Append('|')
                    .Append(polyline.Left).Append('|').Append(polyline.Top).Append('|')
                    .Append(polyline.Width).Append('|').Append(polyline.Height).Append('|');
                AppendPointFingerprint(fingerprint, polyline.Points);
            }
            else if (item is HmiPolygon polygon)
            {
                fingerprint.Append(polygon.Name).Append('|')
                    .Append(polygon.Left).Append('|').Append(polygon.Top).Append('|')
                    .Append(polygon.Width).Append('|').Append(polygon.Height).Append('|');
                AppendPointFingerprint(fingerprint, polygon.Points);
            }
            else if (item is HmiCircle circle)
            {
                fingerprint.Append(circle.Name).Append('|')
                    .Append(circle.CenterX).Append('|').Append(circle.CenterY).Append('|').Append(circle.Radius);
            }
            return fingerprint.ToString();
        }

        private static void AppendPointFingerprint(StringBuilder fingerprint, HmiPointComposition points)
        {
            fingerprint.Append("Points=");
            foreach (var point in points)
            {
                fingerprint.Append(point.X).Append(',').Append(point.Y).Append(';');
            }
        }

        private static string FormatRestyleValue(object? value)
        {
            if (value == null) return "<null>";
            if (value is Color color) return color.ToArgb().ToString("X8", CultureInfo.InvariantCulture);
            if (value.GetType().IsEnum) return Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            if (value is IFormattable formattable) return formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty;
            return value.ToString() ?? string.Empty;
        }

        private static double Clamp01(double value)
        {
            return Math.Max(0.0, Math.Min(1.0, value));
        }

        private static Color InterpolateColor(Color from, Color to, double amount)
        {
            double clamped = Clamp01(amount);
            return Color.FromArgb(
                InterpolateChannel(from.A, to.A, clamped),
                InterpolateChannel(from.R, to.R, clamped),
                InterpolateChannel(from.G, to.G, clamped),
                InterpolateChannel(from.B, to.B, clamped));
        }

        private static int InterpolateChannel(int from, int to, double amount)
        {
            return (int)Math.Round(from + ((to - from) * amount), MidpointRounding.AwayFromZero);
        }

        private static List<string> CompareStaticNativeScreens(HmiScreen source, HmiScreen target)
        {
            var differences = new List<string>();
            CompareValue(differences, "Screen.Width", source.Width, target.Width);
            CompareValue(differences, "Screen.Height", source.Height, target.Height);
            CompareValue(differences, "Screen.Enabled", source.Enabled, target.Enabled);
            CompareValue(differences, "Screen.BackGraphic", source.BackGraphic, target.BackGraphic);
            CompareValue(differences, "Screen.BackGraphicStretchMode", source.BackGraphicStretchMode, target.BackGraphicStretchMode);
            CompareValue(differences, "Screen.HorizontalAlignment", source.HorizontalAlignment, target.HorizontalAlignment);
            CompareValue(differences, "Screen.VerticalAlignment", source.VerticalAlignment, target.VerticalAlignment);

            var sourceItems = source.ScreenItems.ToList();
            var targetItems = target.ScreenItems.ToList();
            if (sourceItems.Count != targetItems.Count)
            {
                differences.Add($"ObjectCount: source={sourceItems.Count}, target={targetItems.Count}");
                return differences;
            }

            for (int index = 0; index < sourceItems.Count; index++)
            {
                var sourceItem = sourceItems[index];
                var targetItem = targetItems[index];
                string prefix = $"Object[{index}]";
                CompareValue(differences, prefix + ".Name", sourceItem.Name, targetItem.Name);
                CompareValue(differences, prefix + ".Type", sourceItem.GetType().FullName, targetItem.GetType().FullName);
                if (sourceItem.GetType() != targetItem.GetType()) continue;

                string[] properties;
                if (sourceItem is HmiPolyline)
                {
                    properties = new[]
                    {
                        "Left", "Top", "Width", "Height", "Enabled", "Visible", "ShowFocusVisual",
                        "StyleItemClass", "TabIndex", "Authorization", "RequireExplicitUnlock", "Opacity",
                        "RotationAngle", "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                        "LineColor", "AlternateLineColor", "LineWidth", "DashType", "CapType", "JoinType",
                        "StartType", "EndType"
                    };
                }
                else if (sourceItem is HmiPolygon)
                {
                    properties = new[]
                    {
                        "Left", "Top", "Width", "Height", "Enabled", "Visible", "ShowFocusVisual",
                        "StyleItemClass", "TabIndex", "Authorization", "RequireExplicitUnlock", "Opacity",
                        "RotationAngle", "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                        "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor", "AlternateBorderColor",
                        "BorderWidth", "DashType", "JoinType", "FillDirection", "FillLevel", "ShowFillLevel"
                    };
                }
                else
                {
                    properties = new[]
                    {
                        "CenterX", "CenterY", "Radius", "Enabled", "Visible", "ShowFocusVisual",
                        "StyleItemClass", "TabIndex", "Authorization", "RequireExplicitUnlock", "Opacity",
                        "RotationAngle", "RotationCenterPlacement", "RotationCenterX", "RotationCenterY",
                        "BackColor", "AlternateBackColor", "BackFillPattern", "BorderColor", "AlternateBorderColor",
                        "BorderWidth", "DashType", "FillDirection", "FillLevel", "ShowFillLevel"
                    };
                }

                CompareSelectedProperties(differences, prefix, sourceItem, targetItem, properties);
                if (sourceItem is HmiPolyline sourcePolyline && targetItem is HmiPolyline targetPolyline)
                {
                    ComparePoints(differences, prefix, sourcePolyline.Points, targetPolyline.Points);
                }
                else if (sourceItem is HmiPolygon sourcePolygon && targetItem is HmiPolygon targetPolygon)
                {
                    ComparePoints(differences, prefix, sourcePolygon.Points, targetPolygon.Points);
                }
            }
            return differences;
        }

        private static void CompareSelectedProperties(List<string> differences, string prefix, object source, object target, IEnumerable<string> propertyNames)
        {
            foreach (string propertyName in propertyNames)
            {
                object? sourceValue = source.GetType().GetProperty(propertyName)?.GetValue(source);
                object? targetValue = target.GetType().GetProperty(propertyName)?.GetValue(target);
                CompareValue(differences, prefix + "." + propertyName, sourceValue, targetValue);
            }
        }

        private static void ComparePoints(List<string> differences, string prefix, HmiPointComposition source, HmiPointComposition target)
        {
            var sourcePoints = source.ToList();
            var targetPoints = target.ToList();
            if (sourcePoints.Count != targetPoints.Count)
            {
                differences.Add($"{prefix}.PointCount: source={sourcePoints.Count}, target={targetPoints.Count}");
                return;
            }
            for (int index = 0; index < sourcePoints.Count; index++)
            {
                if (sourcePoints[index].X != targetPoints[index].X || sourcePoints[index].Y != targetPoints[index].Y)
                {
                    differences.Add(
                        $"{prefix}.Points[{index}]: source=({sourcePoints[index].X},{sourcePoints[index].Y}), " +
                        $"target=({targetPoints[index].X},{targetPoints[index].Y})");
                }
            }
        }

        private static void CompareValue(List<string> differences, string name, object? source, object? target)
        {
            if (!Equals(source, target))
            {
                differences.Add($"{name}: source={source ?? "<null>"}, target={target ?? "<null>"}");
            }
        }

        private static void CreateOne(HmiScreen screen, UnifiedShapeSpec spec)
        {
            switch (spec.Type)
            {
                case "Line":
                    {
                        var line = screen.ScreenItems.Create<HmiLine>(spec.Name);
                        int lx1 = Require(spec.X1, "X1");
                        int ly1 = Require(spec.Y1, "Y1");
                        int lx2 = Require(spec.X2, "X2");
                        int ly2 = Require(spec.Y2, "Y2");
                        int lLeft = Math.Min(lx1, lx2);
                        int lTop = Math.Min(ly1, ly2);
                        line.Left = lLeft;
                        line.Top = lTop;
                        line.Width = (uint)Math.Max(1, Math.Abs(lx2 - lx1));
                        line.Height = (uint)Math.Max(1, Math.Abs(ly2 - ly1));
                        line.X1 = lx1 - lLeft;
                        line.Y1 = ly1 - lTop;
                        line.X2 = lx2 - lLeft;
                        line.Y2 = ly2 - lTop;
                        if (spec.LineColor != null) line.LineColor = ParseColor(spec.LineColor);
                        if (spec.LineWidth.HasValue) line.LineWidth = spec.LineWidth.Value;
                        break;
                    }
                case "Rectangle":
                    {
                        var rect = screen.ScreenItems.Create<HmiRectangle>(spec.Name);
                        rect.Left = Require(spec.Left, "Left");
                        rect.Top = Require(spec.Top, "Top");
                        rect.Width = Require(spec.Width, "Width");
                        rect.Height = Require(spec.Height, "Height");
                        if (spec.BorderColor != null) rect.BorderColor = ParseColor(spec.BorderColor);
                        if (spec.BackColor != null) rect.BackColor = ParseColor(spec.BackColor);
                        if (spec.AlternateBackColor != null) rect.AlternateBackColor = ParseColor(spec.AlternateBackColor);
                        if (spec.BackFillPattern != null)
                        {
                            rect.BackFillPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(spec.BackFillPattern, "back fill pattern");
                        }
                        if (spec.BorderWidth.HasValue) rect.BorderWidth = spec.BorderWidth.Value;
                        if (spec.ShowFillLevel.HasValue) rect.ShowFillLevel = spec.ShowFillLevel.Value;
                        if (spec.FillLevel.HasValue) rect.FillLevel = spec.FillLevel.Value;
                        if (spec.FillDirection != null)
                        {
                            rect.FillDirection = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillDirection>(spec.FillDirection, "fill direction");
                        }
                        break;
                    }
                case "Ellipse":
                    {
                        var ellipse = screen.ScreenItems.Create<HmiEllipse>(spec.Name);
                        ellipse.CenterX = Require(spec.CenterX, "CenterX");
                        ellipse.CenterY = Require(spec.CenterY, "CenterY");
                        ellipse.RadiusX = Require(spec.RadiusX, "RadiusX");
                        ellipse.RadiusY = Require(spec.RadiusY, "RadiusY");
                        if (spec.BorderColor != null) ellipse.BorderColor = ParseColor(spec.BorderColor);
                        if (spec.BackColor != null) ellipse.BackColor = ParseColor(spec.BackColor);
                        // Same omission as Circle: the default alternate colour is pure green.
                        if (spec.AlternateBackColor != null) ellipse.AlternateBackColor = ParseColor(spec.AlternateBackColor);
                        if (spec.BackFillPattern != null)
                        {
                            ellipse.BackFillPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(spec.BackFillPattern, "back fill pattern");
                        }
                        if (spec.BorderWidth.HasValue) ellipse.BorderWidth = spec.BorderWidth.Value;
                        break;
                    }
                case "Circle":
                    {
                        var circle = screen.ScreenItems.Create<HmiCircle>(spec.Name);
                        circle.CenterX = Require(spec.CenterX, "CenterX");
                        circle.CenterY = Require(spec.CenterY, "CenterY");
                        circle.Radius = Require(spec.Radius, "Radius");
                        if (spec.BorderColor != null) circle.BorderColor = ParseColor(spec.BorderColor);
                        if (spec.BackColor != null) circle.BackColor = ParseColor(spec.BackColor);
                        // Without this the circle keeps TIA's default alternate colour, which is
                        // pure green; any gradient pattern then blends grey into green.
                        if (spec.AlternateBackColor != null) circle.AlternateBackColor = ParseColor(spec.AlternateBackColor);
                        if (spec.BackFillPattern != null)
                        {
                            circle.BackFillPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(spec.BackFillPattern, "back fill pattern");
                        }
                        if (spec.BorderWidth.HasValue) circle.BorderWidth = spec.BorderWidth.Value;
                        break;
                    }
                case "Polyline":
                    {
                        var poly = screen.ScreenItems.Create<HmiPolyline>(spec.Name);
                        SetPolylineBoundsAndAnchoredLocalPoints(poly, spec);
                        if (spec.LineColor != null) poly.LineColor = ParseColor(spec.LineColor);
                        if (spec.LineWidth.HasValue) poly.LineWidth = spec.LineWidth.Value;
                        break;
                    }
                case "Polygon":
                    {
                        var polygon = screen.ScreenItems.Create<HmiPolygon>(spec.Name);
                        SetPolygonBoundsAndAnchoredLocalPoints(polygon, spec);
                        if (spec.BorderColor != null) polygon.BorderColor = ParseColor(spec.BorderColor);
                        if (spec.BorderWidth.HasValue) polygon.BorderWidth = spec.BorderWidth.Value;
                        if (spec.BackColor != null) polygon.BackColor = ParseColor(spec.BackColor);
                        if (spec.AlternateBackColor != null) polygon.AlternateBackColor = ParseColor(spec.AlternateBackColor);
                        if (spec.BackFillPattern != null)
                        {
                            polygon.BackFillPattern = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFillPattern>(spec.BackFillPattern, "back fill pattern");
                        }
                        break;
                    }
                case "Text":
                    {
                        var text = screen.ScreenItems.Create<HmiText>(spec.Name);
                        text.Left = Require(spec.Left, "Left");
                        text.Top = Require(spec.Top, "Top");
                        text.Width = Require(spec.Width, "Width");
                        text.Height = Require(spec.Height, "Height");
                        if (spec.ForeColor != null) text.ForeColor = ParseColor(spec.ForeColor);
                        if (spec.FontSize.HasValue) text.Font.Size = spec.FontSize.Value;
                        if (spec.FontWeight != null)
                        {
                            text.Font.Weight = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFontWeight>(spec.FontWeight, "font weight");
                        }
                        if (spec.HorizontalAlignment != null)
                        {
                            text.HorizontalTextAlignment = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiHorizontalAlignment>(spec.HorizontalAlignment, "horizontal alignment");
                        }
                        if (spec.Text != null)
                        {
                            var diag = new System.Text.StringBuilder();
                            foreach (var item in text.Text.Items)
                            {
                                diag.Append($"[lang={item.Language?.Culture?.Name ?? "null"}]");
                            }
                            try
                            {
                                foreach (var item in text.Text.Items)
                                {
                                    // Unified V21 requires a formatted body even for plain labels.
                                    item.Text = spec.Text.TrimStart().StartsWith("<body>", StringComparison.Ordinal)
                                        ? spec.Text
                                        : new System.Xml.Linq.XElement("body", new System.Xml.Linq.XElement("p", spec.Text))
                                            .ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
                                }
                            }
                            catch (Exception exText)
                            {
                                throw new InvalidOperationException($"TextSetFailed items={diag} : {exText.Message}", exText);
                            }
                        }
                        break;
                    }
                case "IOField":
                    {
                        var io = screen.ScreenItems.Create<global::Siemens.Engineering.HmiUnified.UI.Widgets.HmiIOField>(spec.Name);
                        io.Left = Require(spec.Left, "Left");
                        io.Top = Require(spec.Top, "Top");
                        io.Width = Require(spec.Width, "Width");
                        io.Height = Require(spec.Height, "Height");
                        if (spec.Text != null) io.ProcessValue = spec.Text;
                        if (spec.ForeColor != null) io.ForeColor = ParseColor(spec.ForeColor);
                        if (spec.BackColor != null) io.BackColor = ParseColor(spec.BackColor);
                        if (spec.BorderColor != null) io.BorderColor = ParseColor(spec.BorderColor);
                        if (spec.BorderWidth.HasValue) io.BorderWidth = spec.BorderWidth.Value;
                        if (spec.FontSize.HasValue) io.Font.Size = spec.FontSize.Value;
                        if (spec.FontWeight != null)
                        {
                            io.Font.Weight = ParseEnum<global::Siemens.Engineering.HmiUnified.UI.Enum.HmiFontWeight>(spec.FontWeight, "font weight");
                        }
                        break;
                    }
                default:
                    throw new NotSupportedException($"Unsupported shape type '{spec.Type}'.");
            }
        }

        private static TEnum ParseEnum<TEnum>(string value, string description)
            where TEnum : struct
        {
            if (Enum.TryParse(value, true, out TEnum parsed)) return parsed;
            throw new ArgumentException($"Unsupported {description} '{value}'. Valid values: {string.Join(", ", Enum.GetNames(typeof(TEnum)))}.");
        }

        private static void AddPoints(HmiPointComposition points, UnifiedShapeSpec spec)
        {
            if (spec.Points == null || spec.Points.Count < 2)
            {
                throw new ArgumentException("At least two points are required.");
            }

            // V21 creates HmiPolyline/HmiPolygon with two mandatory default
            // points. They cannot be deleted because the collection enforces a
            // minimum size of two. Reuse them by assigning the requested X/Y,
            // then create or remove only points beyond that mandatory pair.
            // Appending without replacing the defaults makes every shape run
            // through the screen origin and renders a fan of spurious lines.
            var existingPoints = points.ToList();
            for (int index = 0; index < spec.Points.Count; index++)
            {
                var requestedPoint = spec.Points[index];
                if (index < existingPoints.Count)
                {
                    existingPoints[index].X = requestedPoint.X;
                    existingPoints[index].Y = requestedPoint.Y;
                }
                else
                {
                    points.Create(requestedPoint.X, requestedPoint.Y);
                }
            }

            for (int index = existingPoints.Count - 1; index >= spec.Points.Count; index--)
            {
                existingPoints[index].Delete();
            }
        }

        private static void SetPolylineBoundsAndAnchoredLocalPoints(HmiPolyline poly, UnifiedShapeSpec spec)
        {
            if (spec.Points == null || spec.Points.Count < 2)
            {
                throw new ArgumentException("At least two points are required.");
            }

            int left = spec.Points.Min(point => point.X);
            int top = spec.Points.Min(point => point.Y);
            uint width = (uint)Math.Max(1, spec.Points.Max(point => point.X) - left);
            uint height = (uint)Math.Max(1, spec.Points.Max(point => point.Y) - top);
            var localPoints = spec.Points
                .Select(point => new UnifiedShapePoint { X = point.X - left, Y = point.Y - top })
                .ToList();

            AddPointsWithOriginAnchor(poly.Points, localPoints);
            poly.Left = left;
            poly.Top = top;
            poly.Width = width;
            poly.Height = height;

            // Setting Width/Height rescales the point coordinates - the polygon path
            // has always compensated for this by reapplying the vertices afterwards,
            // and this path never did. That omission is why polylines of more than a
            // few points were written with the wrong geometry. Reapply once, through
            // a list materialised a single time so both coordinates of a vertex are
            // written to the same point object.
            var live = poly.Points.ToList();
            for (int index = 0; index < localPoints.Count && index < live.Count; index++)
            {
                live[index].X = localPoints[index].X;
                live[index].Y = localPoints[index].Y;
            }
            poly.Left = left;
            poly.Top = top;
            poly.Width = width;
            poly.Height = height;

            // Verify the vertex SEQUENCE actually survived. This path previously
            // returned without checking anything, so a polyline whose points TIA
            // reordered or dropped was reported as created successfully and the
            // caller had no way to know its outline was wrong.
            var expectedKeys = spec.Points.Select(PointKey).ToList();
            var actualKeys = poly.Points
                .Select(point => new UnifiedShapePoint { X = point.X, Y = point.Y })
                .Aggregate(
                    new List<UnifiedShapePoint>(),
                    (result, point) =>
                    {
                        if (result.Count == 0 || result[result.Count - 1].X != point.X || result[result.Count - 1].Y != point.Y)
                        {
                            result.Add(point);
                        }
                        return result;
                    })
                .Select(point => $"{poly.Left + point.X},{poly.Top + point.Y}")
                .ToList();
            if (!actualKeys.SequenceEqual(expectedKeys))
            {
                throw new InvalidOperationException(
                    $"TIA did not retain the requested vertex sequence for polyline '{spec.Name}'. " +
                    $"expected=[{string.Join(";", expectedKeys)}]; " +
                    $"actual=[{string.Join(";", actualKeys)}].");
            }
        }

        private static void SetPolygonBoundsAndAnchoredLocalPoints(HmiPolygon polygon, UnifiedShapeSpec spec)
        {
            if (spec.Points == null || spec.Points.Count < 3)
            {
                throw new ArgumentException("At least three points are required.");
            }

            int left = spec.Points.Min(point => point.X);
            int top = spec.Points.Min(point => point.Y);
            uint width = (uint)Math.Max(1, spec.Points.Max(point => point.X) - left);
            uint height = (uint)Math.Max(1, spec.Points.Max(point => point.Y) - top);
            var localPoints = spec.Points
                .Select(point => new UnifiedShapePoint { X = point.X - left, Y = point.Y - top })
                .ToList();

            if (localPoints.Count == 3)
            {
                polygon.Left = left;
                polygon.Top = top;
                polygon.Width = width;
                polygon.Height = height;
                var trianglePoints = polygon.Points.ToList();
                if (trianglePoints.Count != 3)
                {
                    throw new InvalidOperationException(
                        $"A new Unified triangle exposed {trianglePoints.Count} initial points instead of the required three.");
                }
                for (int index = 0; index < trianglePoints.Count; index++)
                {
                    trianglePoints[index].X = localPoints[index].X;
                    trianglePoints[index].Y = localPoints[index].Y;
                }
                polygon.Left = left;
                polygon.Top = top;
                polygon.Width = width;
                polygon.Height = height;
                for (int index = 0; index < trianglePoints.Count; index++)
                {
                    trianglePoints[index].X = localPoints[index].X;
                    trianglePoints[index].Y = localPoints[index].Y;
                }
                if (!AbsolutePolygonPointKeys(polygon).SequenceEqual(spec.Points.Select(PointKey)))
                {
                    throw new InvalidOperationException(
                        $"TIA did not retain the exact three vertices while creating triangle '{spec.Name}'. " +
                        $"Bounds={polygon.Left},{polygon.Top},{polygon.Width},{polygon.Height}; " +
                        $"actual=[{string.Join(";", AbsolutePolygonPointKeys(polygon))}].");
                }
                return;
            }

            polygon.Left = left;
            polygon.Top = top;
            polygon.Width = width;
            polygon.Height = height;

            // A new V21 polygon exposes three mandatory points. Keep them as
            // real vertices and append the remaining vertices directly. Four
            // temporary extrema prevent TIA from renormalizing the local
            // coordinate system while the mandatory vertices are replaced.
            // Deleting point-composition entries is unreliable in this API, so
            // the extrema are finally collapsed onto the last real vertex as
            // consecutive duplicates. They add no segment and do not change
            // the filled geometry.
            var requestedSlots = polygon.Points.ToList();
            if (requestedSlots.Count != 3)
            {
                throw new InvalidOperationException(
                    $"A new Unified polygon exposed {requestedSlots.Count} initial points instead of the required three.");
            }
            for (int index = requestedSlots.Count; index < localPoints.Count; index++)
            {
                requestedSlots.Add(polygon.Points.Create(localPoints[index].X, localPoints[index].Y));
            }

            var guards = new List<HmiPoint>
            {
                polygon.Points.Create(0, 0),
                polygon.Points.Create((int)width, 0),
                polygon.Points.Create((int)width, (int)height),
                polygon.Points.Create(0, (int)height)
            };

            for (int index = 0; index < requestedSlots.Count; index++)
            {
                requestedSlots[index].X = localPoints[index].X;
                requestedSlots[index].Y = localPoints[index].Y;
            }

            var terminalPoint = localPoints[localPoints.Count - 1];
            foreach (var guard in guards)
            {
                guard.X = terminalPoint.X;
                guard.Y = terminalPoint.Y;
            }
            polygon.Left = left;
            polygon.Top = top;
            polygon.Width = width;
            polygon.Height = height;

            // Setting Width/Height can rescale point coordinates. Reapply the
            // requested coordinates once after the final bounds are fixed and
            // do not resize the object again afterwards.
            //
            // Collapse the guards FIRST and the real vertices LAST. Writing a
            // point can make TIA renormalize the shape and rescale the others,
            // so whichever group is written last is the one guaranteed to hold
            // its requested values - and that has to be the real geometry.
            foreach (var guard in guards)
            {
                guard.X = terminalPoint.X;
                guard.Y = terminalPoint.Y;
            }
            for (int index = 0; index < requestedSlots.Count; index++)
            {
                requestedSlots[index].X = localPoints[index].X;
                requestedSlots[index].Y = localPoints[index].Y;
            }

            var actualPointKeys = AbsolutePolygonPointKeys(polygon).ToList();
            var expectedPointKeys = spec.Points.Select(PointKey).ToList();
            var normalizedActualPoints = polygon.Points
                .Select(point => new UnifiedShapePoint { X = point.X, Y = point.Y })
                .Aggregate(
                    new List<UnifiedShapePoint>(),
                    (result, point) =>
                    {
                        if (result.Count == 0 || result[result.Count - 1].X != point.X || result[result.Count - 1].Y != point.Y)
                        {
                            result.Add(point);
                        }
                        return result;
                    });
            if (polygon.Left != left || polygon.Top != top || polygon.Width != width || polygon.Height != height ||
                normalizedActualPoints.Count < 3 ||
                polygon.Points.Any(point => point.X < 0 || point.Y < 0 || point.X > width || point.Y > height))
            {
                throw new InvalidOperationException(
                    $"TIA produced invalid bounds or out-of-bounds vertices while creating polygon '{spec.Name}'. " +
                    $"Bounds={polygon.Left},{polygon.Top},{polygon.Width},{polygon.Height}; " +
                    $"actual=[{string.Join(";", actualPointKeys)}].");
            }

            // The requested vertex SEQUENCE must survive, not just the bounding
            // box. Reordered vertices keep the bounds intact while changing the
            // outline, so a bounds-only check passes on visibly wrong geometry.
            // The collapsed guards show up as consecutive duplicates of the last
            // real vertex and add no segment, so compare the deduplicated run.
            var actualSequence = normalizedActualPoints
                .Select(point => $"{polygon.Left + point.X},{polygon.Top + point.Y}")
                .ToList();
            if (!actualSequence.SequenceEqual(expectedPointKeys))
            {
                throw new InvalidOperationException(
                    $"TIA did not retain the requested vertex sequence for polygon '{spec.Name}'. " +
                    $"expected=[{string.Join(";", expectedPointKeys)}]; " +
                    $"actual=[{string.Join(";", actualSequence)}].");
            }
        }

        private static void AddPointsWithOriginAnchor(HmiPointComposition points, IReadOnlyList<UnifiedShapePoint> requestedPoints)
        {
            var existingPoints = points.ToList();
            if (existingPoints.Count < 2)
            {
                throw new InvalidOperationException("The HMI point collection did not expose its mandatory points.");
            }

            for (int index = existingPoints.Count - 1; index >= 2; index--)
            {
                existingPoints[index].Delete();
            }

            var anchor = existingPoints[0];
            anchor.X = 0;
            anchor.Y = 0;
            existingPoints[1].X = requestedPoints[0].X;
            existingPoints[1].Y = requestedPoints[0].Y;
            points.Create(requestedPoints[1].X, requestedPoints[1].Y);

            for (int index = 2; index < requestedPoints.Count; index++)
            {
                points.Create(requestedPoints[index].X, requestedPoints[index].Y);
            }

            anchor.Delete();
        }

        private static T Require<T>(T? value, string propertyName) where T : struct
        {
            if (!value.HasValue) throw new ArgumentException($"Property '{propertyName}' is required for this shape type.");
            return value.Value;
        }

        private static Color ParseColor(string hex)
        {
            return ColorTranslator.FromHtml(hex);
        }
    }
}

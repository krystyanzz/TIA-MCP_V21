using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace TiaMcpServer.Siemens.Unified
{
    public sealed class UnifiedApiException : Exception
    {
        public string Stage { get; }
        public UnifiedApiException(string stage, string message, Exception? inner = null) : base($"Unified API stage '{stage}': {message}", inner) { Stage = stage; }
    }

    public sealed class UnifiedCompatibilityService
    {
        public object RequireProperty(object target, string stage, params string[] names)
        {
            foreach (string name in names)
            {
                var property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
                if (property != null)
                {
                    try { return property.GetValue(target) ?? throw new UnifiedApiException(stage, $"Property '{name}' returned null on {target.GetType().FullName}."); }
                    catch (TargetInvocationException ex) { throw new UnifiedApiException(stage, $"Reading '{name}' failed: {ex.InnerException?.Message ?? ex.Message}", ex.InnerException ?? ex); }
                }
            }
            throw new UnifiedApiException(stage, $"None of [{string.Join(", ", names)}] exists on {target.GetType().FullName}. TIA version {Engineering.TiaMajorVersion} is not supported for this operation.");
        }

        public object? OptionalProperty(object target, params string[] names)
        {
            foreach (string name in names)
            {
                var property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
                if (property != null) return property.GetValue(target);
            }
            return null;
        }

        public IEnumerable<object> Enumerate(object? composition)
        {
            if (composition is IEnumerable values) foreach (var value in values) if (value != null) yield return value;
        }

        public object InvokeCreate(object composition, string stage, params object[] arguments)
        {
            var methods = composition.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name == "Create" && m.GetParameters().Length == arguments.Length);
            foreach (var method in methods)
            {
                var parameters = method.GetParameters();
                if (!CanConvert(arguments, parameters)) continue;
                try { return method.Invoke(composition, ConvertArguments(arguments, parameters)) ?? throw new UnifiedApiException(stage, "Create returned null."); }
                catch (TargetInvocationException ex) { throw new UnifiedApiException(stage, ex.InnerException?.Message ?? ex.Message, ex.InnerException ?? ex); }
            }
            throw new UnifiedApiException(stage, $"No compatible Create({string.Join(", ", arguments.Select(a => a?.GetType().Name ?? "null"))}) exists on {composition.GetType().FullName}.");
        }

        public void SetRequired(object target, string stage, string name, object? value)
        {
            var property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property == null || !property.CanWrite) throw new UnifiedApiException(stage, $"Writable property '{name}' does not exist on {target.GetType().FullName}.");
            try { property.SetValue(target, ConvertValue(value, property.PropertyType)); }
            catch (Exception ex) { throw new UnifiedApiException(stage, $"Could not set '{name}': {ex.Message}", ex); }
        }

        public bool TrySet(object target, string name, object? value)
        {
            var property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property == null || !property.CanWrite) return false;
            try { property.SetValue(target, ConvertValue(value, property.PropertyType)); return true; } catch { return false; }
        }

        public void DeleteCreated(object target, string stage)
        {
            var method = target.GetType().GetMethod("Delete", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (method == null) throw new UnifiedApiException(stage, $"Delete() is unavailable on newly created {target.GetType().FullName}.");
            try { method.Invoke(target, null); } catch (TargetInvocationException ex) { throw new UnifiedApiException(stage, ex.InnerException?.Message ?? ex.Message, ex.InnerException ?? ex); }
        }

        private static bool CanConvert(object[] values, ParameterInfo[] parameters)
        {
            for (int i = 0; i < values.Length; i++) if (values[i] != null && !parameters[i].ParameterType.IsInstanceOfType(values[i]) && !(values[i] is IConvertible)) return false;
            return true;
        }
        private static object?[] ConvertArguments(object[] values, ParameterInfo[] parameters) => values.Select((v, i) => ConvertValue(v, parameters[i].ParameterType)).ToArray();
        private static object? ConvertValue(object? value, Type type)
        {
            if (value == null) return null;
            Type target = Nullable.GetUnderlyingType(type) ?? type;
            if (target.IsInstanceOfType(value)) return value;
            if (target.IsEnum && value is string text) return Enum.Parse(target, text, true);
            return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
        }
    }
}

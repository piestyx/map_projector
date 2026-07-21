using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace mapproj;

public partial class Main
{
    private static bool TryGetIntProperty(object target, string propertyName, out int value)
    {
        value = 0;
        object propertyValue = TryGetPropertyValue(target, propertyName);
        if (propertyValue == null)
        {
            return false;
        }

        try
        {
            if (propertyValue is int intValue)
            {
                value = intValue;
                return true;
            }

            if (propertyValue is long longValue &&
                longValue >= int.MinValue &&
                longValue <= int.MaxValue)
            {
                value = (int)longValue;
                return true;
            }

            if (propertyValue is uint uintValue && uintValue <= int.MaxValue)
            {
                value = (int)uintValue;
                return true;
            }

            if (propertyValue is ulong ulongValue && ulongValue <= int.MaxValue)
            {
                value = (int)ulongValue;
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool TryGetBoolProperty(object target, string propertyName, out bool value)
    {
        value = false;
        object propertyValue = TryGetPropertyValue(target, propertyName);
        if (propertyValue == null)
        {
            return false;
        }

        try
        {
            if (propertyValue is bool boolValue)
            {
                value = boolValue;
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static object TryGetPropertyValue(object target, string propertyName)
    {
        if (target == null)
        {
            return null;
        }

        try
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.Instance);
            return property == null ? null : property.GetValue(target, null);
        }
        catch
        {
            return null;
        }
    }

    private static object TryGetFieldValueRecursive(object target, string fieldName)
    {
        if (target == null)
        {
            return null;
        }

        try
        {
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(
                    fieldName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (field != null)
                {
                    return field.GetValue(target);
                }

                type = type.BaseType;
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static bool TryGetIntFieldValueRecursive(object target, string fieldName, out int value)
    {
        value = 0;
        object fieldValue = TryGetFieldValueRecursive(target, fieldName);
        if (fieldValue == null)
        {
            return false;
        }

        try
        {
            if (fieldValue is int intValue)
            {
                value = intValue;
                return true;
            }

            if (fieldValue is long longValue &&
                longValue >= int.MinValue &&
                longValue <= int.MaxValue)
            {
                value = (int)longValue;
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool TryReadIntLikeFieldValueRecursive(object target, string fieldName, out int value)
    {
        value = 0;
        object fieldValue = TryGetFieldValueRecursive(target, fieldName);
        return TryConvertToInt(fieldValue, out value);
    }

    private static bool TryConvertToInt(object value, out int intValue)
    {
        intValue = 0;
        try
        {
            if (value is int directInt)
            {
                intValue = directInt;
                return true;
            }

            if (value is short shortValue)
            {
                intValue = shortValue;
                return true;
            }

            if (value is long longValue &&
                longValue >= int.MinValue &&
                longValue <= int.MaxValue)
            {
                intValue = (int)longValue;
                return true;
            }

            if (value is byte byteValue)
            {
                intValue = byteValue;
                return true;
            }
        }
        catch
        {
            intValue = 0;
            return false;
        }

        return false;
    }

    private static object TryInvokeParameterlessMethod(object target, string methodName)
    {
        if (target == null)
        {
            return null;
        }

        try
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
            return method == null ? null : method.Invoke(target, null);
        }
        catch
        {
            return null;
        }
    }

    private static object TryInvokeMethod(object target, string methodName, params object[] args)
    {
        if (target == null)
        {
            return null;
        }

        if (args == null)
        {
            args = new object[0];
        }

        try
        {
            MethodInfo[] methods = target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != methodName)
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != args.Length ||
                    !AreMethodArgumentsCompatible(parameters, args))
                {
                    continue;
                }

                return method.Invoke(target, args);
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static bool AreMethodArgumentsCompatible(ParameterInfo[] parameters, object[] args)
    {
        for (int i = 0; i < parameters.Length; i++)
        {
            object arg = args[i];
            Type parameterType = parameters[i].ParameterType;
            if (arg == null)
            {
                if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) == null)
                {
                    return false;
                }

                continue;
            }

            if (!parameterType.IsInstanceOfType(arg))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryResolveLocalizedText(object text, object localizationResolver, out string resolvedText)
    {
        resolvedText = null;
        if (text == null || localizationResolver == null)
        {
            return false;
        }

        object styleProvider = TryGetDefaultTextStyleProvider();
        if (styleProvider == null)
        {
            return false;
        }

        try
        {
            StringBuilder builder = new StringBuilder();
            MethodInfo[] methods = text.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != "Build")
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 3 ||
                    !parameters[0].ParameterType.IsAssignableFrom(typeof(StringBuilder)) ||
                    !parameters[1].ParameterType.IsInstanceOfType(localizationResolver) ||
                    !parameters[2].ParameterType.IsInstanceOfType(styleProvider))
                {
                    continue;
                }

                object result = method.Invoke(text, new[] { builder, localizationResolver, styleProvider });
                if (TryGetNonEmptyString(builder, out resolvedText))
                {
                    return true;
                }

                if (TryGetNonEmptyString(result, out resolvedText))
                {
                    return true;
                }
            }
        }
        catch
        {
            resolvedText = null;
            return false;
        }

        return false;
    }

    private static object TryGetDefaultTextStyleProvider()
    {
        try
        {
            Type type = ResolveLoadedType(
                "Core.Localization.DefaultTextStyleProvider",
                "Core.Localization");
            if (type == null)
            {
                return null;
            }

            FieldInfo instanceField = type.GetField(
                "Instance",
                BindingFlags.Public | BindingFlags.Static);
            if (instanceField != null)
            {
                return instanceField.GetValue(null);
            }

            PropertyInfo instanceProperty = type.GetProperty(
                "Instance",
                BindingFlags.Public | BindingFlags.Static);
            return instanceProperty == null ? null : instanceProperty.GetValue(null, null);
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeRichTextPlain(
        string richText,
        out IReadOnlyList<InputHintSurface> inputHints)
    {
        inputHints = new List<InputHintSurface>();
        if (string.IsNullOrWhiteSpace(richText))
        {
            return null;
        }

        string textWithoutMarkup = StripRichTextMarkup(richText, out inputHints);
        string normalized = NormalizeWhitespace(textWithoutMarkup);
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private static string StripRichTextMarkup(
        string richText,
        out IReadOnlyList<InputHintSurface> inputHints)
    {
        StringBuilder builder = new StringBuilder();
        List<InputHintSurface> hints = new List<InputHintSurface>();
        int transparentColorDepth = 0;
        int i = 0;
        while (i < richText.Length)
        {
            char c = richText[i];
            if (c == '<')
            {
                int tagEnd = richText.IndexOf('>', i + 1);
                if (tagEnd < 0)
                {
                    if (transparentColorDepth == 0)
                    {
                        builder.Append(c);
                    }

                    i++;
                    continue;
                }

                string tag = richText.Substring(i + 1, tagEnd - i - 1);
                if (IsSpriteTag(tag) &&
                    transparentColorDepth == 0 &&
                    TryExtractTagAttribute(tag, "name", out string spriteName))
                {
                    builder.Append(spriteName);
                    hints.Add(new InputHintSurface
                    {
                        Kind = ClassifyInputHintKind(spriteName),
                        Name = spriteName,
                        Source = "sprite_tag"
                    });
                }
                else if (IsTransparentColorStartTag(tag))
                {
                    transparentColorDepth++;
                }
                else if (IsColorEndTag(tag) && transparentColorDepth > 0)
                {
                    transparentColorDepth--;
                }

                i = tagEnd + 1;
                continue;
            }

            if (transparentColorDepth == 0)
            {
                builder.Append(c);
            }

            i++;
        }

        inputHints = hints;
        return builder.ToString();
    }

    private static bool IsSpriteTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        string trimmed = tag.Trim();
        return trimmed.Equals("sprite", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("sprite ", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryExtractTagAttribute(string tag, string attributeName, out string value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(attributeName))
        {
            return false;
        }

        int searchIndex = 0;
        while (searchIndex < tag.Length)
        {
            int attributeIndex = tag.IndexOf(attributeName, searchIndex, StringComparison.OrdinalIgnoreCase);
            if (attributeIndex < 0)
            {
                return false;
            }

            bool hasValidPrefix = attributeIndex == 0 ||
                                  char.IsWhiteSpace(tag[attributeIndex - 1]);
            int afterName = attributeIndex + attributeName.Length;
            if (!hasValidPrefix || afterName >= tag.Length)
            {
                searchIndex = afterName;
                continue;
            }

            while (afterName < tag.Length && char.IsWhiteSpace(tag[afterName]))
            {
                afterName++;
            }

            if (afterName >= tag.Length || tag[afterName] != '=')
            {
                searchIndex = afterName;
                continue;
            }

            int valueStart = afterName + 1;
            while (valueStart < tag.Length && char.IsWhiteSpace(tag[valueStart]))
            {
                valueStart++;
            }

            if (valueStart >= tag.Length)
            {
                return false;
            }

            char quote = tag[valueStart];
            if (quote == '"' || quote == '\'')
            {
                int valueEnd = tag.IndexOf(quote, valueStart + 1);
                if (valueEnd <= valueStart)
                {
                    return false;
                }

                value = tag.Substring(valueStart + 1, valueEnd - valueStart - 1).Trim();
                return !string.IsNullOrWhiteSpace(value);
            }

            int unquotedEnd = valueStart;
            while (unquotedEnd < tag.Length && !char.IsWhiteSpace(tag[unquotedEnd]))
            {
                unquotedEnd++;
            }

            value = tag.Substring(valueStart, unquotedEnd - valueStart).Trim();
            return !string.IsNullOrWhiteSpace(value);
        }

        return false;
    }

    private static string ClassifyInputHintKind(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "unknown";
        }

        string normalized = name.ToLowerInvariant();
        if (normalized.IndexOf("click", StringComparison.Ordinal) >= 0 ||
            normalized.IndexOf("mouse", StringComparison.Ordinal) >= 0 ||
            normalized.IndexOf("wheel", StringComparison.Ordinal) >= 0)
        {
            return "mouse";
        }

        if (normalized.IndexOf("key", StringComparison.Ordinal) >= 0 ||
            normalized == "space" ||
            normalized == "enter" ||
            normalized == "return" ||
            normalized == "esc" ||
            normalized == "escape" ||
            normalized == "shift" ||
            normalized == "ctrl" ||
            normalized == "control" ||
            normalized == "alt" ||
            normalized == "tab" ||
            normalized == "delete" ||
            normalized == "backspace" ||
            normalized.Length == 1)
        {
            return "keyboard";
        }

        return "unknown";
    }

    private static bool IsTransparentColorStartTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        string trimmed = tag.Trim();
        const string prefix = "color=";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string color = trimmed.Substring(prefix.Length).Trim().Trim('"', '\'');
        return color.Length == 9 &&
               color[0] == '#' &&
               color.EndsWith("00", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsColorEndTag(string tag)
    {
        return string.Equals(tag?.Trim(), "/color", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeWhitespace(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        StringBuilder builder = new StringBuilder();
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString().Trim();
    }

    private static bool TryReadSerializedPlacerId(object serial, out string id)
    {
        id = null;
        if (serial == null)
        {
            return false;
        }

        object value = TryGetPropertyValue(serial, "Id") ??
                       TryGetFieldValueRecursive(serial, "Id") ??
                       TryGetFieldValueRecursive(serial, "<Id>k__BackingField");
        if (TryGetNonEmptyString(value, out id))
        {
            return true;
        }

        return TryGetNonEmptyString(serial, out id);
    }

    private static bool TryGetNonEmptyString(object value, out string text)
    {
        text = null;
        if (value == null)
        {
            return false;
        }

        try
        {
            text = value.ToString();
        }
        catch
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            text = null;
            return false;
        }

        Type valueType = value.GetType();
        if (text == valueType.FullName || text == valueType.Name)
        {
            text = null;
            return false;
        }

        return true;
    }

    private static bool TryCountEnumerableBounded(IEnumerable enumerable, int maxItems, out int count)
    {
        count = 0;
        if (enumerable == null)
        {
            return false;
        }

        try
        {
            foreach (object unused in enumerable)
            {
                count++;
                if (count > maxItems)
                {
                    count = 0;
                    return false;
                }
            }

            return true;
        }
        catch
        {
            count = 0;
            return false;
        }
    }

    private static Type ResolveLoadedType(string typeName, string assemblyName)
    {
        Type type = Type.GetType(typeName + ", " + assemblyName);
        if (type != null)
        {
            return type;
        }

        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            AssemblyName loadedAssemblyName = assemblies[i].GetName();
            if (loadedAssemblyName.Name != assemblyName)
            {
                continue;
            }

            type = assemblies[i].GetType(typeName, throwOnError: false);
            if (type != null)
            {
                return type;
            }
        }

        return null;
    }
}

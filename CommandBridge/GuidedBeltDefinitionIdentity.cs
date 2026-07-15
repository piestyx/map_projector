using System;
using System.Collections.Generic;

namespace mapproj;

internal static class GuidedBeltDefinitionIdentity
{
    internal static bool MatchesNativeEntry(
        string expectedDefinition,
        string actualDefinition,
        string expectedCell,
        string actualCell,
        string expectedRotation,
        string actualRotation,
        ISet<string> nativePathDefinitionIds)
    {
        return nativePathDefinitionIds != null &&
               !string.IsNullOrWhiteSpace(expectedDefinition) &&
               !string.IsNullOrWhiteSpace(actualDefinition) &&
               nativePathDefinitionIds.Contains(expectedDefinition) &&
               nativePathDefinitionIds.Contains(actualDefinition) &&
               string.Equals(expectedCell, actualCell, StringComparison.Ordinal) &&
               string.Equals(expectedRotation, actualRotation, StringComparison.Ordinal);
    }
}

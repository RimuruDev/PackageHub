/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;
using System.Collections.Generic;

namespace AbyssMoth
{
    internal static class PackageHubService
    {
        internal static PackageHubCatalogEntry NormalizeEntry(PackageHubCatalogEntry sourceEntry)
        {
            if (sourceEntry == null)
                return null;

            return new PackageHubCatalogEntry
            {
                displayName = string.IsNullOrWhiteSpace(sourceEntry.displayName)
                    ? sourceEntry.packageName?.Trim() ?? string.Empty
                    : sourceEntry.displayName.Trim(),
                packageName = string.IsNullOrWhiteSpace(sourceEntry.packageName)
                    ? string.Empty
                    : sourceEntry.packageName.Trim(),
                installIdentifier = string.IsNullOrWhiteSpace(sourceEntry.installIdentifier)
                    ? string.Empty
                    : sourceEntry.installIdentifier.Trim(),
                repositoryUrl = string.IsNullOrWhiteSpace(sourceEntry.repositoryUrl)
                    ? string.Empty
                    : sourceEntry.repositoryUrl.Trim(),
                group = string.IsNullOrWhiteSpace(sourceEntry.group)
                    ? PackageHubConstants.OtherGroup
                    : sourceEntry.group.Trim(),
                sourceKind = ParseSourceKind(sourceEntry.sourceKind).ToString(),
                description = string.IsNullOrWhiteSpace(sourceEntry.description)
                    ? string.Empty
                    : sourceEntry.description.Trim()
            };
        }

        internal static PackageHubCatalogEntry[] NormalizeCatalog(PackageHubCatalogFile catalog)
        {
            if (catalog == null || catalog.packages == null || catalog.packages.Length == 0)
                return Array.Empty<PackageHubCatalogEntry>();

            var entries = new List<PackageHubCatalogEntry>(catalog.packages.Length);
            for (var i = 0; i < catalog.packages.Length; i++)
            {
                var sourceEntry = catalog.packages[i];
                if (sourceEntry == null || string.IsNullOrWhiteSpace(sourceEntry.packageName))
                    continue;

                if (string.IsNullOrWhiteSpace(sourceEntry.installIdentifier))
                    continue;

                entries.Add(NormalizeEntry(sourceEntry));
            }

            entries.Sort(CompareEntries);
            return entries.ToArray();
        }

        internal static Dictionary<string, PackageHubInstalledPackage> BuildInstalledPackageMap(
            IReadOnlyList<PackageHubInstalledPackage> installedPackages)
        {
            var map = new Dictionary<string, PackageHubInstalledPackage>(StringComparer.OrdinalIgnoreCase);
            if (installedPackages == null)
                return map;

            for (var i = 0; i < installedPackages.Count; i++)
            {
                var package = installedPackages[i];
                if (package == null || string.IsNullOrWhiteSpace(package.PackageName))
                    continue;

                map[package.PackageName] = package;
            }

            return map;
        }

        internal static PackageHubPackageState[] BuildStates(
            IReadOnlyList<PackageHubCatalogEntry> catalogEntries,
            IReadOnlyDictionary<string, PackageHubInstalledPackage> installedPackages)
        {
            if (catalogEntries == null || catalogEntries.Count == 0)
                return Array.Empty<PackageHubPackageState>();

            var states = new PackageHubPackageState[catalogEntries.Count];
            for (var i = 0; i < catalogEntries.Count; i++)
            {
                var entry = catalogEntries[i];
                PackageHubInstalledPackage installedPackage = null;
                installedPackages?.TryGetValue(entry.packageName, out installedPackage);

                var sourceKind = ParseSourceKind(entry.sourceKind);
                var requestedVersion = GetRequestedVersion(entry.installIdentifier, sourceKind);
                var statusText = BuildStatusText(installedPackage, requestedVersion);

                states[i] = new PackageHubPackageState(
                    entry,
                    sourceKind,
                    installedPackage,
                    requestedVersion,
                    statusText);
            }

            return states;
        }

        internal static PackageHubOperationPlan BuildPlan(
            PackageHubBatchAction action,
            IReadOnlyList<PackageHubPackageState> selectedStates)
        {
            if (selectedStates == null || selectedStates.Count == 0)
                return null;

            var additions = new List<string>(selectedStates.Count);
            var removals = new List<string>(selectedStates.Count);
            var affectedCount = 0;

            for (var i = 0; i < selectedStates.Count; i++)
            {
                var state = selectedStates[i];
                if (state == null)
                    continue;

                switch (action)
                {
                    case PackageHubBatchAction.Install:
                        if (state.IsInstalled)
                            continue;

                        additions.Add(state.Entry.installIdentifier);
                        affectedCount++;
                        break;

                    case PackageHubBatchAction.Remove:
                        if (!state.IsInstalled)
                            continue;

                        removals.Add(state.Entry.packageName);
                        affectedCount++;
                        break;

                    case PackageHubBatchAction.Update:
                        if (!state.IsInstalled)
                            continue;

                        additions.Add(state.Entry.installIdentifier);
                        affectedCount++;
                        break;
                }
            }

            if (affectedCount == 0)
                return null;

            return new PackageHubOperationPlan(
                action,
                $"{action} {affectedCount} package(s)",
                additions.ToArray(),
                removals.ToArray());
        }

        internal static int GetGroupPriority(string group) =>
            string.Equals(group, PackageHubConstants.AbyssMothGroup, StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        internal static string GetRequestedVersion(string installIdentifier, PackageHubSourceKind sourceKind)
        {
            if (sourceKind != PackageHubSourceKind.Registry || string.IsNullOrWhiteSpace(installIdentifier))
                return string.Empty;

            var atIndex = installIdentifier.LastIndexOf('@');
            if (atIndex <= 0 || atIndex >= installIdentifier.Length - 1)
                return string.Empty;

            return installIdentifier.Substring(atIndex + 1).Trim();
        }

        private static int CompareEntries(PackageHubCatalogEntry left, PackageHubCatalogEntry right)
        {
            if (ReferenceEquals(left, right))
                return 0;

            if (left == null)
                return 1;

            if (right == null)
                return -1;

            var groupComparison = GetGroupPriority(left.group).CompareTo(GetGroupPriority(right.group));
            if (groupComparison != 0)
                return groupComparison;

            groupComparison = string.Compare(left.group, right.group, StringComparison.OrdinalIgnoreCase);
            if (groupComparison != 0)
                return groupComparison;

            return string.Compare(left.displayName, right.displayName, StringComparison.OrdinalIgnoreCase);
        }

        internal static PackageHubSourceKind ParseSourceKind(string sourceKind) =>
            string.Equals(sourceKind, PackageHubSourceKind.Registry.ToString(), StringComparison.OrdinalIgnoreCase)
                ? PackageHubSourceKind.Registry
                : PackageHubSourceKind.Git;

        private static string BuildStatusText(PackageHubInstalledPackage installedPackage, string requestedVersion)
        {
            if (installedPackage == null)
                return "Not installed";

            if (!string.IsNullOrWhiteSpace(requestedVersion) &&
                !string.Equals(installedPackage.Version, requestedVersion, StringComparison.OrdinalIgnoreCase))
            {
                return $"Installed {installedPackage.Version} (target {requestedVersion})";
            }

            if (!string.IsNullOrWhiteSpace(installedPackage.Version))
                return $"Installed {installedPackage.Version}";

            return "Installed";
        }
    }
}

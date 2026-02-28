/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;

namespace AbyssMoth
{
    internal enum PackageHubSourceKind
    {
        Git,
        Registry
    }

    internal enum PackageHubBatchAction
    {
        Install,
        Remove,
        Update
    }

    [Serializable]
    internal sealed class PackageHubCatalogFile
    {
        public PackageHubCatalogEntry[] packages;
    }

    [Serializable]
    internal sealed class PackageHubCatalogEntry
    {
        public string displayName;
        public string packageName;
        public string installIdentifier;
        public string repositoryUrl;
        public string group;
        public string sourceKind;
        public string description;
    }

    internal sealed class PackageHubInstalledPackage
    {
        public PackageHubInstalledPackage(string packageName, string displayName, string version, string sourceLabel)
        {
            PackageName = packageName ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Version = version ?? string.Empty;
            SourceLabel = sourceLabel ?? string.Empty;
        }

        public string PackageName { get; }
        public string DisplayName { get; }
        public string Version { get; }
        public string SourceLabel { get; }
    }

    internal sealed class PackageHubPackageState
    {
        public PackageHubPackageState(
            PackageHubCatalogEntry entry,
            PackageHubSourceKind sourceKind,
            PackageHubInstalledPackage installedPackage,
            string requestedVersion,
            string statusText)
        {
            Entry = entry;
            SourceKind = sourceKind;
            InstalledPackage = installedPackage;
            RequestedVersion = requestedVersion ?? string.Empty;
            StatusText = statusText ?? string.Empty;
        }

        public PackageHubCatalogEntry Entry { get; }
        public PackageHubSourceKind SourceKind { get; }
        public PackageHubInstalledPackage InstalledPackage { get; }
        public string RequestedVersion { get; }
        public string StatusText { get; }

        public bool IsInstalled => InstalledPackage != null;
    }

    internal sealed class PackageHubOperationPlan
    {
        public PackageHubOperationPlan(
            PackageHubBatchAction action,
            string summary,
            string[] additions,
            string[] removals)
        {
            Action = action;
            Summary = summary ?? string.Empty;
            Additions = additions ?? Array.Empty<string>();
            Removals = removals ?? Array.Empty<string>();
        }

        public PackageHubBatchAction Action { get; }
        public string Summary { get; }
        public string[] Additions { get; }
        public string[] Removals { get; }

        public bool IsEmpty => Additions.Length == 0 && Removals.Length == 0;
    }
}

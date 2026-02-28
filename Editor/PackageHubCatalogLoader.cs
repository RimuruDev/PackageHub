/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;
using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;

namespace AbyssMoth
{
    internal static class PackageHubCatalogLoader
    {
        internal static PackageHubCatalogEntry[] LoadCatalog(
            string overrideCatalogPath,
            out string activeCatalogPath,
            out string warningMessage)
        {
            warningMessage = string.Empty;

            if (!string.IsNullOrWhiteSpace(overrideCatalogPath))
            {
                var normalizedOverridePath = NormalizePath(overrideCatalogPath);
                if (TryLoadCatalogFromPath(normalizedOverridePath, out activeCatalogPath, out warningMessage, out var overrideEntries))
                    return overrideEntries;

                warningMessage = string.Concat(warningMessage, " Falling back to the bundled catalog.");
            }

            var defaultCatalogPath = GetDefaultCatalogPath();
            if (TryLoadCatalogFromPath(defaultCatalogPath, out activeCatalogPath, out var defaultWarning, out var defaultEntries))
            {
                if (!string.IsNullOrWhiteSpace(defaultWarning))
                    warningMessage = string.IsNullOrWhiteSpace(warningMessage)
                        ? defaultWarning
                        : string.Concat(warningMessage, " ", defaultWarning);

                return defaultEntries;
            }

            warningMessage = string.IsNullOrWhiteSpace(warningMessage)
                ? defaultWarning
                : string.Concat(warningMessage, " ", defaultWarning);
            activeCatalogPath = defaultCatalogPath;
            return Array.Empty<PackageHubCatalogEntry>();
        }

        internal static bool LoadCatalogFromPath(
            string catalogPath,
            out PackageHubCatalogEntry[] entries,
            out string warningMessage)
        {
            return TryLoadCatalogFromPath(
                NormalizePath(catalogPath),
                out _,
                out warningMessage,
                out entries);
        }

        internal static PackageHubCatalogEntry[] ParseCatalogJson(string json, out string warningMessage)
        {
            warningMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                warningMessage = "Catalog JSON is empty.";
                return Array.Empty<PackageHubCatalogEntry>();
            }

            try
            {
                var catalog = UnityEngine.JsonUtility.FromJson<PackageHubCatalogFile>(json);
                return PackageHubService.NormalizeCatalog(catalog);
            }
            catch (Exception exception)
            {
                warningMessage = exception.Message;
                return Array.Empty<PackageHubCatalogEntry>();
            }
        }

        internal static string GetDefaultCatalogPath()
        {
            var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PackageHubCatalogLoader).Assembly);
            if (packageInfo != null && !string.IsNullOrWhiteSpace(packageInfo.resolvedPath))
                return NormalizePath(Path.Combine(packageInfo.resolvedPath, PackageHubConstants.DefaultCatalogFileName));

            return FindCatalogPathFromAssets();
        }

        internal static string NormalizePath(string path) =>
            string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Trim().Replace('\\', '/');

        private static string FindCatalogPathFromAssets()
        {
            var guids = AssetDatabase.FindAssets(PackageHubConstants.EditorAssemblyName);
            for (var i = 0; i < guids.Length; i++)
            {
                var asmdefPath = NormalizePath(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (string.IsNullOrWhiteSpace(asmdefPath) ||
                    !asmdefPath.EndsWith(
                        "/" + PackageHubConstants.EditorAssemblyDefinitionFileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var editorFolderPath = Path.GetDirectoryName(asmdefPath);
                if (string.IsNullOrWhiteSpace(editorFolderPath))
                    continue;

                var packageRootPath = NormalizePath(Path.GetDirectoryName(editorFolderPath));
                if (string.IsNullOrWhiteSpace(packageRootPath))
                    continue;

                var catalogPath = NormalizePath(Path.Combine(packageRootPath, PackageHubConstants.DefaultCatalogFileName));
                if (File.Exists(catalogPath))
                    return catalogPath;
            }

            return string.Empty;
        }

        private static bool TryLoadCatalogFromPath(
            string catalogPath,
            out string activeCatalogPath,
            out string warningMessage,
            out PackageHubCatalogEntry[] entries)
        {
            activeCatalogPath = NormalizePath(catalogPath);
            warningMessage = string.Empty;
            entries = Array.Empty<PackageHubCatalogEntry>();

            if (string.IsNullOrWhiteSpace(activeCatalogPath))
            {
                warningMessage = "Catalog path is empty.";
                return false;
            }

            if (!File.Exists(activeCatalogPath))
            {
                warningMessage = $"Catalog file was not found: {activeCatalogPath}";
                return false;
            }

            var json = File.ReadAllText(activeCatalogPath);
            entries = ParseCatalogJson(json, out warningMessage);
            return entries.Length > 0;
        }
    }
}

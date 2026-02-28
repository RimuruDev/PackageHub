/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using UnityEditor;
using UnityEngine;

namespace AbyssMoth
{
    internal static class PackageHubCatalogBuilderService
    {
        private const string GitHubApiBaseUrl = "https://api.github.com/repos/";
        private const string GitHubRawBaseUrl = "https://raw.githubusercontent.com/";

        internal static PackageHubCatalogEntry CreateBlankEntry() =>
            new PackageHubCatalogEntry
            {
                displayName = string.Empty,
                packageName = string.Empty,
                installIdentifier = string.Empty,
                repositoryUrl = string.Empty,
                group = PackageHubConstants.AbyssMothGroup,
                sourceKind = PackageHubSourceKind.Git.ToString(),
                description = string.Empty
            };

        internal static PackageHubCatalogEntry CloneEntry(PackageHubCatalogEntry sourceEntry) =>
            PackageHubService.NormalizeEntry(sourceEntry) ?? CreateBlankEntry();

        internal static PackageHubCatalogEntry CreateDraftFromGitUrl(string rawGitUrl, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (!TryParseGitHubRepository(rawGitUrl, out var owner, out var repositoryName, out errorMessage))
                return null;

            var entry = CreateBlankEntry();
            entry.displayName = FormatRepositoryDisplayName(repositoryName);
            entry.installIdentifier = BuildGitInstallIdentifier(owner, repositoryName);
            entry.repositoryUrl = BuildRepositoryUrl(owner, repositoryName);
            entry.group = InferGroup(string.Empty, owner, repositoryName);
            entry.sourceKind = PackageHubSourceKind.Git.ToString();

            if (IsSelfReference(entry))
            {
                errorMessage = "Package Hub cannot add itself to its own catalog.";
                return null;
            }

            return PackageHubService.NormalizeEntry(entry);
        }

        internal static PackageHubCatalogEntry AutoFillFromGitUrl(string rawGitUrl, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (!TryParseGitHubRepository(rawGitUrl, out var owner, out var repositoryName, out errorMessage))
                return null;

            try
            {
                using var client = CreateHttpClient();
                var repositoryInfoJson = client
                    .GetStringAsync($"{GitHubApiBaseUrl}{owner}/{repositoryName}")
                    .GetAwaiter()
                    .GetResult();

                var repositoryInfo = JsonUtility.FromJson<GitHubRepositoryInfo>(repositoryInfoJson);
                if (repositoryInfo == null || string.IsNullOrWhiteSpace(repositoryInfo.default_branch))
                {
                    errorMessage = "GitHub repository metadata could not be read.";
                    return null;
                }

                var packageJsonUrl = $"{GitHubRawBaseUrl}{owner}/{repositoryName}/{repositoryInfo.default_branch}/{PackageHubConstants.DefaultCatalogFileName}".Replace(
                    PackageHubConstants.DefaultCatalogFileName,
                    "package.json");

                var packageJson = client
                    .GetStringAsync(packageJsonUrl)
                    .GetAwaiter()
                    .GetResult();

                var packageMetadata = JsonUtility.FromJson<RemotePackageJson>(packageJson);
                if (packageMetadata == null || string.IsNullOrWhiteSpace(packageMetadata.name))
                {
                    errorMessage = "Remote package.json could not be parsed.";
                    return null;
                }

                var entry = new PackageHubCatalogEntry
                {
                    displayName = string.IsNullOrWhiteSpace(packageMetadata.displayName)
                        ? FormatRepositoryDisplayName(repositoryName)
                        : packageMetadata.displayName,
                    packageName = packageMetadata.name,
                    installIdentifier = BuildGitInstallIdentifier(owner, repositoryName),
                    repositoryUrl = string.IsNullOrWhiteSpace(repositoryInfo.html_url)
                        ? BuildRepositoryUrl(owner, repositoryName)
                        : repositoryInfo.html_url,
                    group = InferGroup(packageMetadata.name, owner, repositoryName),
                    sourceKind = PackageHubSourceKind.Git.ToString(),
                    description = packageMetadata.description ?? string.Empty
                };

                entry = PackageHubService.NormalizeEntry(entry);
                if (IsSelfReference(entry))
                {
                    errorMessage = "Package Hub cannot add itself to its own catalog.";
                    return null;
                }

                return entry;
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return null;
            }
        }

        internal static bool ValidateCatalog(IReadOnlyList<PackageHubCatalogEntry> entries, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (entries == null)
            {
                errorMessage = "Catalog entry list is null.";
                return false;
            }

            for (var i = 0; i < entries.Count; i++)
            {
                var entryError = GetEntryValidationMessage(entries, i);
                if (string.IsNullOrWhiteSpace(entryError))
                    continue;

                errorMessage = $"Entry {i + 1}: {entryError}";
                return false;
            }

            return true;
        }

        internal static string GetEntryValidationMessage(IReadOnlyList<PackageHubCatalogEntry> entries, int entryIndex)
        {
            if (entries == null || entryIndex < 0 || entryIndex >= entries.Count)
                return "Invalid catalog entry.";

            var entry = PackageHubService.NormalizeEntry(entries[entryIndex]);
            if (entry == null)
                return "Entry is null.";

            if (string.IsNullOrWhiteSpace(entry.displayName))
                return "Display Name is required.";

            if (string.IsNullOrWhiteSpace(entry.packageName))
                return "Package Name is required.";

            if (string.IsNullOrWhiteSpace(entry.installIdentifier))
                return "Install Identifier is required.";

            if (IsSelfReference(entry))
                return "Package Hub cannot add itself to its own catalog.";

            for (var i = 0; i < entries.Count; i++)
            {
                if (i == entryIndex)
                    continue;

                var otherEntry = PackageHubService.NormalizeEntry(entries[i]);
                if (otherEntry == null)
                    continue;

                if (string.Equals(entry.packageName, otherEntry.packageName, StringComparison.OrdinalIgnoreCase))
                    return "Duplicate package name.";

                var entryIdentity = GetComparableIdentity(entry);
                var otherIdentity = GetComparableIdentity(otherEntry);
                if (!string.IsNullOrWhiteSpace(entryIdentity) &&
                    string.Equals(entryIdentity, otherIdentity, StringComparison.OrdinalIgnoreCase))
                {
                    return "Duplicate package source.";
                }
            }

            return string.Empty;
        }

        internal static bool SaveCatalog(string targetPath, IReadOnlyList<PackageHubCatalogEntry> entries, out string errorMessage)
        {
            errorMessage = string.Empty;
            var normalizedPath = PackageHubCatalogLoader.NormalizePath(targetPath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                errorMessage = "Target catalog path is empty.";
                return false;
            }

            if (!ValidateCatalog(entries, out errorMessage))
                return false;

            try
            {
                var directoryPath = Path.GetDirectoryName(normalizedPath);
                if (!string.IsNullOrWhiteSpace(directoryPath) && !Directory.Exists(directoryPath))
                    Directory.CreateDirectory(directoryPath);

                var json = BuildCatalogJson(entries);
                File.WriteAllText(normalizedPath, json);
                AssetDatabase.Refresh();
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return false;
            }
        }

        internal static string BuildCatalogJson(IReadOnlyList<PackageHubCatalogEntry> entries)
        {
            var normalizedEntries = new List<PackageHubCatalogEntry>();
            if (entries != null)
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    var normalizedEntry = PackageHubService.NormalizeEntry(entries[i]);
                    if (normalizedEntry != null)
                        normalizedEntries.Add(normalizedEntry);
                }
            }

            var catalog = new PackageHubCatalogFile
            {
                packages = normalizedEntries.ToArray()
            };

            return JsonUtility.ToJson(catalog, prettyPrint: true);
        }

        internal static bool TryParseGitHubRepository(
            string rawGitUrl,
            out string owner,
            out string repositoryName,
            out string errorMessage)
        {
            owner = string.Empty;
            repositoryName = string.Empty;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(rawGitUrl))
            {
                errorMessage = "Git URL is empty.";
                return false;
            }

            var normalizedUrl = rawGitUrl.Trim();
            if (normalizedUrl.StartsWith("git+", StringComparison.OrdinalIgnoreCase))
                normalizedUrl = normalizedUrl.Substring(4);

            if (!Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var uri))
            {
                errorMessage = "Git URL is not a valid absolute URL.";
                return false;
            }

            if (!uri.Host.Contains("github.com", StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "Auto fill currently supports GitHub URLs only.";
                return false;
            }

            var pathSegments = uri.AbsolutePath.Trim('/').Split('/');
            if (pathSegments.Length < 2)
            {
                errorMessage = "GitHub URL must include owner and repository name.";
                return false;
            }

            owner = pathSegments[0].Trim();
            repositoryName = TrimGitSuffix(pathSegments[1].Trim());
            if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repositoryName))
            {
                errorMessage = "GitHub URL must include owner and repository name.";
                return false;
            }

            return true;
        }

        internal static bool IsSelfReference(PackageHubCatalogEntry entry)
        {
            if (entry == null)
                return false;

            if (string.Equals(entry.packageName, PackageHubConstants.SelfPackageName, StringComparison.OrdinalIgnoreCase))
                return true;

            if (TryParseGitHubRepository(entry.installIdentifier, out var owner, out var repositoryName, out _) ||
                TryParseGitHubRepository(entry.repositoryUrl, out owner, out repositoryName, out _))
            {
                return string.Equals(repositoryName, "PackageHub", StringComparison.OrdinalIgnoreCase) &&
                       (string.Equals(owner, "RimuruDev", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(owner, "AbyssMoth", StringComparison.OrdinalIgnoreCase));
            }

            return false;
        }

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AbyssMothPackageHub", "1.0"));
            client.Timeout = TimeSpan.FromSeconds(10d);
            return client;
        }

        private static string GetComparableIdentity(PackageHubCatalogEntry entry)
        {
            if (entry == null)
                return string.Empty;

            if (TryParseGitHubRepository(entry.installIdentifier, out var owner, out var repositoryName, out _) ||
                TryParseGitHubRepository(entry.repositoryUrl, out owner, out repositoryName, out _))
            {
                return $"{owner}/{repositoryName}".ToLowerInvariant();
            }

            return entry.installIdentifier?.Trim().ToLowerInvariant() ?? string.Empty;
        }

        private static string BuildGitInstallIdentifier(string owner, string repositoryName) =>
            $"{BuildRepositoryUrl(owner, repositoryName)}.git";

        private static string BuildRepositoryUrl(string owner, string repositoryName) =>
            $"https://github.com/{owner}/{repositoryName}";

        private static string InferGroup(string packageName, string owner, string repositoryName)
        {
            if (!string.IsNullOrWhiteSpace(packageName) &&
                packageName.StartsWith("com.abyssmoth.", StringComparison.OrdinalIgnoreCase))
            {
                return PackageHubConstants.AbyssMothGroup;
            }

            if (string.Equals(owner, "AbyssMoth", StringComparison.OrdinalIgnoreCase) ||
                repositoryName.Contains("AbyssMoth", StringComparison.OrdinalIgnoreCase))
            {
                return PackageHubConstants.AbyssMothGroup;
            }

            if (string.Equals(owner, "RimuruDev", StringComparison.OrdinalIgnoreCase))
                return PackageHubConstants.RimuruDevToolsGroup;

            return PackageHubConstants.OtherGroup;
        }

        private static string FormatRepositoryDisplayName(string repositoryName)
        {
            if (string.IsNullOrWhiteSpace(repositoryName))
                return string.Empty;

            var displayName = repositoryName.Replace('-', ' ').Replace('_', ' ');
            return displayName.Trim();
        }

        private static string TrimGitSuffix(string repositoryName) =>
            repositoryName.EndsWith(".git", StringComparison.OrdinalIgnoreCase)
                ? repositoryName.Substring(0, repositoryName.Length - 4)
                : repositoryName;

        [Serializable]
        private sealed class GitHubRepositoryInfo
        {
            public string default_branch;
            public string html_url;
        }

        [Serializable]
        private sealed class RemotePackageJson
        {
            public string name;
            public string displayName;
            public string description;
        }
    }
}

/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AbyssMoth
{
    public sealed class PackageHubCatalogBuilderWindow : EditorWindow
    {
        private readonly List<PackageHubCatalogEntry> entries = new List<PackageHubCatalogEntry>();

        private Vector2 scrollPosition;
        private string targetCatalogPath = string.Empty;
        private string quickAddGitUrl = string.Empty;
        private string statusMessage = PackageHubConstants.ReadyMessage;
        private string warningMessage = string.Empty;
        private bool hasCatalogChanges;

        [MenuItem(PackageHubConstants.CatalogBuilderMenuPath, priority = 101)]
        private static void OpenWindowFromMenu() =>
            OpenWindow(string.Empty);

        internal static void OpenWindow(string preferredCatalogPath)
        {
            var window = GetWindow<PackageHubCatalogBuilderWindow>(PackageHubConstants.CatalogBuilderWindowTitle);
            window.minSize = new Vector2(PackageHubConstants.MinWindowWidth, PackageHubConstants.MinWindowHeight);
            window.Initialize(preferredCatalogPath);
            window.Show();
        }

        private void OnEnable()
        {
            minSize = new Vector2(PackageHubConstants.MinWindowWidth, PackageHubConstants.MinWindowHeight);
            titleContent = new GUIContent(PackageHubConstants.CatalogBuilderWindowTitle);

            if (string.IsNullOrWhiteSpace(targetCatalogPath))
            {
                targetCatalogPath = EditorPrefs.GetString(
                    PackageHubConstants.CatalogBuilderTargetPathKey,
                    PackageHubCatalogLoader.GetDefaultCatalogPath());
            }

            if (entries.Count == 0)
                ReloadCatalog();
        }

        private void OnGUI()
        {
            DrawHeader();
            DrawTargetPathControls();
            DrawQuickAddControls();
            DrawEntryList();
        }

        private void Initialize(string preferredCatalogPath)
        {
            if (!string.IsNullOrWhiteSpace(preferredCatalogPath))
                targetCatalogPath = PackageHubCatalogLoader.NormalizePath(preferredCatalogPath);

            ReloadCatalog();
        }

        private void DrawHeader()
        {
            EditorGUILayout.HelpBox(
                "Build and edit Package Hub catalogs without writing JSON by hand. "
                + "You can add packages from a GitHub URL, auto fill metadata, edit entries, and save the catalog file.",
                MessageType.Info);

            if (!string.IsNullOrWhiteSpace(statusMessage))
                EditorGUILayout.HelpBox(statusMessage, MessageType.None);

            if (!string.IsNullOrWhiteSpace(warningMessage))
                EditorGUILayout.HelpBox(warningMessage, MessageType.Warning);
        }

        private void DrawTargetPathControls()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Catalog File", EditorStyles.boldLabel);

            targetCatalogPath = EditorGUILayout.TextField("Target Path", targetCatalogPath);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Browse", GUILayout.Width(80f)))
                BrowseTargetCatalogPath();

            if (GUILayout.Button("Reload", GUILayout.Width(80f)))
                ReloadCatalog();

            if (GUILayout.Button("Save", GUILayout.Width(80f)))
                SaveCatalog(saveAs: false);

            if (GUILayout.Button("Save As", GUILayout.Width(80f)))
                SaveCatalog(saveAs: true);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.LabelField(
                hasCatalogChanges ? "Unsaved changes are present." : "Catalog state is in sync with the last save.",
                EditorStyles.miniLabel);

            EditorGUILayout.EndVertical();
        }

        private void DrawQuickAddControls()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Quick Add", EditorStyles.boldLabel);
            quickAddGitUrl = EditorGUILayout.TextField("Git URL", quickAddGitUrl);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Auto Fill + Add"))
                AutoFillAndAddEntry();

            if (GUILayout.Button("Add Draft From URL"))
                AddDraftFromGitUrl();

            if (GUILayout.Button("+ Blank"))
                AddBlankEntry();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawEntryList()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Entries ({entries.Count})", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Validate", GUILayout.Width(80f)))
                ValidateEntries();
            EditorGUILayout.EndHorizontal();

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            if (entries.Count == 0)
            {
                EditorGUILayout.HelpBox("The catalog is empty. Add a package with + Blank or a Git URL.", MessageType.None);
            }
            else
            {
                for (var i = 0; i < entries.Count; i++)
                    DrawEntryCard(i);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawEntryCard(int index)
        {
            if (index < 0 || index >= entries.Count)
                return;

            var entry = entries[index];
            if (entry == null)
                return;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"{index + 1}. {entry.displayName}", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Auto Fill", GUILayout.Width(80f)))
                AutoFillExistingEntry(index);

            if (GUILayout.Button("Up", GUILayout.Width(44f)))
                MoveEntry(index, -1);

            if (GUILayout.Button("Down", GUILayout.Width(54f)))
                MoveEntry(index, 1);

            if (GUILayout.Button("Remove", GUILayout.Width(70f)))
            {
                RemoveEntry(index);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                return;
            }
            EditorGUILayout.EndHorizontal();

            var updatedDisplayName = EditorGUILayout.TextField("Display Name", entry.displayName ?? string.Empty);
            var updatedPackageName = EditorGUILayout.TextField("Package Name", entry.packageName ?? string.Empty);
            var updatedInstallIdentifier = EditorGUILayout.TextField("Install Identifier", entry.installIdentifier ?? string.Empty);
            var updatedRepositoryUrl = EditorGUILayout.TextField("Repository Url", entry.repositoryUrl ?? string.Empty);
            var updatedGroup = EditorGUILayout.TextField("Group", entry.group ?? string.Empty);
            var sourceKind = PackageHubService.ParseSourceKind(entry.sourceKind);
            var updatedSourceKind = (PackageHubSourceKind)EditorGUILayout.EnumPopup("Source Kind", sourceKind);

            EditorGUILayout.LabelField("Description");
            var updatedDescription = EditorGUILayout.TextArea(
                entry.description ?? string.Empty,
                GUILayout.MinHeight(PackageHubConstants.BuilderDescriptionHeight));

            if (!string.Equals(updatedDisplayName, entry.displayName, StringComparison.Ordinal) ||
                !string.Equals(updatedPackageName, entry.packageName, StringComparison.Ordinal) ||
                !string.Equals(updatedInstallIdentifier, entry.installIdentifier, StringComparison.Ordinal) ||
                !string.Equals(updatedRepositoryUrl, entry.repositoryUrl, StringComparison.Ordinal) ||
                !string.Equals(updatedGroup, entry.group, StringComparison.Ordinal) ||
                updatedSourceKind.ToString() != entry.sourceKind ||
                !string.Equals(updatedDescription, entry.description, StringComparison.Ordinal))
            {
                entry.displayName = updatedDisplayName;
                entry.packageName = updatedPackageName;
                entry.installIdentifier = updatedInstallIdentifier;
                entry.repositoryUrl = updatedRepositoryUrl;
                entry.group = updatedGroup;
                entry.sourceKind = updatedSourceKind.ToString();
                entry.description = updatedDescription;
                hasCatalogChanges = true;
            }

            var validationMessage = PackageHubCatalogBuilderService.GetEntryValidationMessage(entries, index);
            if (!string.IsNullOrWhiteSpace(validationMessage))
                EditorGUILayout.HelpBox(validationMessage, MessageType.Warning);

            EditorGUILayout.EndVertical();
        }

        private void BrowseTargetCatalogPath()
        {
            var startDirectory = string.IsNullOrWhiteSpace(targetCatalogPath)
                ? Application.dataPath
                : Path.GetDirectoryName(targetCatalogPath);

            var selectedPath = EditorUtility.OpenFilePanel("Select Package Hub Catalog", startDirectory ?? Application.dataPath, "json");
            if (string.IsNullOrWhiteSpace(selectedPath))
                return;

            targetCatalogPath = PackageHubCatalogLoader.NormalizePath(selectedPath);
            EditorPrefs.SetString(PackageHubConstants.CatalogBuilderTargetPathKey, targetCatalogPath);
            ReloadCatalog();
        }

        private void ReloadCatalog()
        {
            warningMessage = string.Empty;
            statusMessage = PackageHubConstants.ReadyMessage;

            var sourcePath = string.IsNullOrWhiteSpace(targetCatalogPath)
                ? PackageHubCatalogLoader.GetDefaultCatalogPath()
                : PackageHubCatalogLoader.NormalizePath(targetCatalogPath);

            targetCatalogPath = sourcePath;
            EditorPrefs.SetString(PackageHubConstants.CatalogBuilderTargetPathKey, sourcePath ?? string.Empty);

            entries.Clear();
            if (!PackageHubCatalogLoader.LoadCatalogFromPath(sourcePath, out var loadedEntries, out warningMessage))
            {
                hasCatalogChanges = false;
                Repaint();
                return;
            }

            for (var i = 0; i < loadedEntries.Length; i++)
                entries.Add(PackageHubCatalogBuilderService.CloneEntry(loadedEntries[i]));

            hasCatalogChanges = false;
            statusMessage = $"Loaded {entries.Count} entries.";
            Repaint();
        }

        private void SaveCatalog(bool saveAs)
        {
            warningMessage = string.Empty;

            if (saveAs || string.IsNullOrWhiteSpace(targetCatalogPath))
            {
                var startDirectory = string.IsNullOrWhiteSpace(targetCatalogPath)
                    ? Application.dataPath
                    : Path.GetDirectoryName(targetCatalogPath);

                var selectedPath = EditorUtility.SaveFilePanel(
                    "Save Package Hub Catalog",
                    startDirectory ?? Application.dataPath,
                    PackageHubConstants.DefaultCatalogFileName,
                    "json");

                if (string.IsNullOrWhiteSpace(selectedPath))
                    return;

                targetCatalogPath = PackageHubCatalogLoader.NormalizePath(selectedPath);
            }

            if (!PackageHubCatalogBuilderService.SaveCatalog(targetCatalogPath, entries, out warningMessage))
                return;

            statusMessage = $"Saved catalog to {targetCatalogPath}";
            hasCatalogChanges = false;
            EditorPrefs.SetString(PackageHubConstants.CatalogBuilderTargetPathKey, targetCatalogPath);
            PackageHubWindow.RefreshAllOpenWindows();
        }

        private void AddBlankEntry()
        {
            entries.Add(PackageHubCatalogBuilderService.CreateBlankEntry());
            hasCatalogChanges = true;
            statusMessage = "Blank entry added.";
            warningMessage = string.Empty;
        }

        private void AddDraftFromGitUrl()
        {
            warningMessage = string.Empty;
            var entry = PackageHubCatalogBuilderService.CreateDraftFromGitUrl(quickAddGitUrl, out warningMessage);
            TryAppendEntry(entry, "Draft entry added from Git URL.");
        }

        private void AutoFillAndAddEntry()
        {
            warningMessage = string.Empty;
            EditorUtility.DisplayProgressBar(PackageHubConstants.CatalogBuilderWindowTitle, "Fetching package metadata from GitHub...", 0.5f);
            try
            {
                var entry = PackageHubCatalogBuilderService.AutoFillFromGitUrl(quickAddGitUrl, out warningMessage);
                TryAppendEntry(entry, "Catalog entry added from GitHub metadata.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private void AutoFillExistingEntry(int index)
        {
            if (index < 0 || index >= entries.Count)
                return;

            var sourceUrl = !string.IsNullOrWhiteSpace(entries[index].installIdentifier)
                ? entries[index].installIdentifier
                : entries[index].repositoryUrl;

            warningMessage = string.Empty;
            EditorUtility.DisplayProgressBar(PackageHubConstants.CatalogBuilderWindowTitle, "Refreshing package metadata from GitHub...", 0.5f);
            try
            {
                var refreshedEntry = PackageHubCatalogBuilderService.AutoFillFromGitUrl(sourceUrl, out warningMessage);
                if (refreshedEntry == null)
                    return;

                var previousEntry = entries[index];
                entries[index] = refreshedEntry;
                hasCatalogChanges = true;

                var validationMessage = PackageHubCatalogBuilderService.GetEntryValidationMessage(entries, index);
                if (!string.IsNullOrWhiteSpace(validationMessage))
                {
                    entries[index] = previousEntry;
                    warningMessage = validationMessage;
                    return;
                }

                statusMessage = $"Refreshed metadata for {refreshedEntry.displayName}.";
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private void MoveEntry(int index, int direction)
        {
            var newIndex = index + direction;
            if (index < 0 || index >= entries.Count || newIndex < 0 || newIndex >= entries.Count)
                return;

            (entries[index], entries[newIndex]) = (entries[newIndex], entries[index]);
            hasCatalogChanges = true;
        }

        private void RemoveEntry(int index)
        {
            if (index < 0 || index >= entries.Count)
                return;

            entries.RemoveAt(index);
            hasCatalogChanges = true;
            statusMessage = "Entry removed.";
            warningMessage = string.Empty;
        }

        private void ValidateEntries()
        {
            if (PackageHubCatalogBuilderService.ValidateCatalog(entries, out warningMessage))
            {
                statusMessage = "Catalog validation passed.";
                warningMessage = string.Empty;
            }
        }

        private void TryAppendEntry(PackageHubCatalogEntry entry, string successMessage)
        {
            if (entry == null)
                return;

            entries.Add(entry);
            var validationMessage = PackageHubCatalogBuilderService.GetEntryValidationMessage(entries, entries.Count - 1);
            if (!string.IsNullOrWhiteSpace(validationMessage))
            {
                entries.RemoveAt(entries.Count - 1);
                warningMessage = validationMessage;
                return;
            }

            hasCatalogChanges = true;
            statusMessage = successMessage;
        }
    }
}

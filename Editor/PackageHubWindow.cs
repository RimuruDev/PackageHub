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
    public sealed class PackageHubWindow : EditorWindow
    {
        private readonly Dictionary<string, bool> selectionByPackageName =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private PackageHubPackageState[] packageStates = Array.Empty<PackageHubPackageState>();
        private Vector2 scrollPosition;
        private string searchText = string.Empty;
        private string overrideCatalogPath = string.Empty;
        private string activeCatalogPath = string.Empty;
        private string catalogWarningMessage = string.Empty;
        private GUIStyle searchFieldStyle;
        private GUIStyle wrappedMiniLabel;

        [MenuItem(PackageHubConstants.MenuPath, priority = 100)]
        private static void OpenWindow()
        {
            var window = GetWindow<PackageHubWindow>(PackageHubConstants.WindowTitle);
            window.minSize = new Vector2(PackageHubConstants.MinWindowWidth, PackageHubConstants.MinWindowHeight);
            window.Show();
        }

        private void OnEnable()
        {
            minSize = new Vector2(PackageHubConstants.MinWindowWidth, PackageHubConstants.MinWindowHeight);
            titleContent = new GUIContent(PackageHubConstants.WindowTitle);
            overrideCatalogPath = EditorPrefs.GetString(PackageHubConstants.OverrideCatalogPathKey, string.Empty);
            PackageHubOperationController.StateChanged += OnOperationStateChanged;
            RefreshCatalogAndStates();
        }

        private void OnDisable() =>
            PackageHubOperationController.StateChanged -= OnOperationStateChanged;

        private void OnGUI()
        {
            if (wrappedMiniLabel == null)
            {
                wrappedMiniLabel = new GUIStyle(EditorStyles.miniLabel)
                {
                    wordWrap = true
                };
            }

            if (searchFieldStyle == null)
                searchFieldStyle = ResolveSearchFieldStyle();

            DrawHeader();
            DrawCatalogControls();
            DrawSelectionToolbar();
            DrawBatchActions();
            DrawPackageList();
        }

        private void DrawHeader()
        {
            EditorGUILayout.HelpBox(
                "Manage your curated AbyssMoth and RimuruDev packages from one window. "
                + "You can install, remove, update, and batch-process selected packages.",
                MessageType.Info);

            var operationMessage = PackageHubOperationController.StatusMessage;
            if (!string.IsNullOrWhiteSpace(operationMessage))
            {
                EditorGUILayout.HelpBox(
                    PackageHubOperationController.PendingCount > 0
                        ? $"{operationMessage} Pending batches: {PackageHubOperationController.PendingCount}"
                        : operationMessage,
                    MessageType.None);
            }
        }

        private void DrawCatalogControls()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Catalog", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            var updatedOverridePath = EditorGUILayout.TextField("Override Path", overrideCatalogPath);
            if (!string.Equals(updatedOverridePath, overrideCatalogPath, StringComparison.Ordinal))
                overrideCatalogPath = updatedOverridePath;

            if (GUILayout.Button("Browse", GUILayout.Width(70f)))
                BrowseOverrideCatalogPath();

            if (GUILayout.Button("Apply", GUILayout.Width(70f)))
                ApplyOverrideCatalogPath();

            if (GUILayout.Button("Clear", GUILayout.Width(70f)))
                ClearOverrideCatalogPath();

            if (GUILayout.Button("Builder", GUILayout.Width(70f)))
                OpenCatalogBuilder();
            EditorGUILayout.EndHorizontal();

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("Active Catalog", activeCatalogPath);
            }

            if (!string.IsNullOrWhiteSpace(catalogWarningMessage))
                EditorGUILayout.HelpBox(catalogWarningMessage, MessageType.Warning);

            EditorGUILayout.EndVertical();
        }

        private void DrawSelectionToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            try
            {
                var updatedSearchText = GUILayout.TextField(searchText, searchFieldStyle);
                if (!string.Equals(updatedSearchText, searchText, StringComparison.Ordinal))
                    searchText = updatedSearchText;

                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60f)))
                    RefreshCatalogAndStates();

                if (GUILayout.Button("Select Missing", EditorStyles.toolbarButton, GUILayout.Width(95f)))
                    SetSelectionByInstallationState(installed: false);

                if (GUILayout.Button("Select Installed", EditorStyles.toolbarButton, GUILayout.Width(98f)))
                    SetSelectionByInstallationState(installed: true);

                if (GUILayout.Button("Select All", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    SetSelectionForVisiblePackages(true);

                if (GUILayout.Button("Clear Selection", EditorStyles.toolbarButton, GUILayout.Width(96f)))
                    SetSelectionForVisiblePackages(false);
            }
            finally
            {
                EditorGUILayout.EndHorizontal();
            }
        }

        private void DrawBatchActions()
        {
            var selectedVisibleStates = GetSelectedVisibleStates();
            var installedStates = GetInstalledStates();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button($"Install Selected ({CountPlanItems(PackageHubBatchAction.Install, selectedVisibleStates)})"))
                EnqueuePlan(PackageHubService.BuildPlan(PackageHubBatchAction.Install, selectedVisibleStates));

            if (GUILayout.Button($"Update Selected ({CountPlanItems(PackageHubBatchAction.Update, selectedVisibleStates)})"))
                EnqueuePlan(PackageHubService.BuildPlan(PackageHubBatchAction.Update, selectedVisibleStates));

            if (GUILayout.Button($"Remove Selected ({CountPlanItems(PackageHubBatchAction.Remove, selectedVisibleStates)})"))
                EnqueuePlan(PackageHubService.BuildPlan(PackageHubBatchAction.Remove, selectedVisibleStates));

            if (GUILayout.Button($"Update All Installed ({installedStates.Count})"))
                EnqueuePlan(PackageHubService.BuildPlan(PackageHubBatchAction.Update, installedStates));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
        }

        private void DrawPackageList()
        {
            var visibleStates = GetVisibleStates();
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

            if (visibleStates.Count == 0)
            {
                EditorGUILayout.HelpBox("No packages match the current catalog or search filter.", MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            var currentGroup = string.Empty;
            for (var i = 0; i < visibleStates.Count; i++)
            {
                var state = visibleStates[i];
                if (!string.Equals(currentGroup, state.Entry.group, StringComparison.OrdinalIgnoreCase))
                {
                    currentGroup = state.Entry.group;
                    EditorGUILayout.Space(4f);
                    EditorGUILayout.LabelField(currentGroup, EditorStyles.boldLabel);
                }

                DrawPackageCard(state);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawPackageCard(PackageHubPackageState state)
        {
            if (state == null)
                return;

            var isSelected = IsSelected(state.Entry.packageName);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();

            var updatedSelection = GUILayout.Toggle(isSelected, GUIContent.none, GUILayout.Width(18f));
            if (updatedSelection != isSelected)
                selectionByPackageName[state.Entry.packageName] = updatedSelection;

            EditorGUILayout.BeginVertical();
            EditorGUILayout.LabelField(state.Entry.displayName, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(state.Entry.packageName, EditorStyles.miniLabel);
            if (!string.IsNullOrWhiteSpace(state.Entry.description))
                EditorGUILayout.LabelField(state.Entry.description, wrappedMiniLabel);
            EditorGUILayout.EndVertical();

            GUILayout.FlexibleSpace();
            GUILayout.Label(state.StatusText, GUILayout.Width(PackageHubConstants.StatusColumnWidth));

            if (!string.IsNullOrWhiteSpace(state.Entry.repositoryUrl) &&
                GUILayout.Button("Repo", GUILayout.Width(PackageHubConstants.RepoButtonWidth)))
            {
                Application.OpenURL(state.Entry.repositoryUrl);
            }

            if (!state.IsInstalled)
            {
                if (GUILayout.Button("Install", GUILayout.Width(PackageHubConstants.ActionButtonWidth)))
                    EnqueueSingle(state, PackageHubBatchAction.Install);
            }
            else
            {
                if (GUILayout.Button("Update", GUILayout.Width(PackageHubConstants.ActionButtonWidth)))
                    EnqueueSingle(state, PackageHubBatchAction.Update);

                if (GUILayout.Button("Remove", GUILayout.Width(PackageHubConstants.ActionButtonWidth)))
                    EnqueueSingle(state, PackageHubBatchAction.Remove);
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void RefreshCatalogAndStates()
        {
            var catalogEntries = PackageHubCatalogLoader.LoadCatalog(
                overrideCatalogPath,
                out activeCatalogPath,
                out catalogWarningMessage);

            var installedPackages = PackageHubUnityAdapter.GetInstalledPackages();
            var installedMap = PackageHubService.BuildInstalledPackageMap(installedPackages);
            packageStates = PackageHubService.BuildStates(catalogEntries, installedMap);

            for (var i = 0; i < packageStates.Length; i++)
            {
                var packageName = packageStates[i].Entry.packageName;
                if (!selectionByPackageName.ContainsKey(packageName))
                    selectionByPackageName[packageName] = false;
            }

            Repaint();
        }

        private void OnOperationStateChanged()
        {
            if (!PackageHubOperationController.HasPendingWork)
                RefreshCatalogAndStates();
            else
                Repaint();
        }

        private void BrowseOverrideCatalogPath()
        {
            var startDirectory = string.IsNullOrWhiteSpace(overrideCatalogPath)
                ? Path.GetDirectoryName(activeCatalogPath)
                : Path.GetDirectoryName(overrideCatalogPath);

            var selectedPath = EditorUtility.OpenFilePanel("Select Package Hub Catalog", startDirectory ?? string.Empty, "json");
            if (string.IsNullOrWhiteSpace(selectedPath))
                return;

            overrideCatalogPath = PackageHubCatalogLoader.NormalizePath(selectedPath);
            ApplyOverrideCatalogPath();
        }

        private void ApplyOverrideCatalogPath()
        {
            overrideCatalogPath = PackageHubCatalogLoader.NormalizePath(overrideCatalogPath);
            EditorPrefs.SetString(PackageHubConstants.OverrideCatalogPathKey, overrideCatalogPath);
            RefreshCatalogAndStates();
        }

        private void ClearOverrideCatalogPath()
        {
            overrideCatalogPath = string.Empty;
            EditorPrefs.DeleteKey(PackageHubConstants.OverrideCatalogPathKey);
            RefreshCatalogAndStates();
        }

        private void OpenCatalogBuilder()
        {
            var preferredCatalogPath = string.IsNullOrWhiteSpace(overrideCatalogPath)
                ? activeCatalogPath
                : overrideCatalogPath;

            EditorPrefs.SetString(
                PackageHubConstants.CatalogBuilderTargetPathKey,
                PackageHubCatalogLoader.NormalizePath(preferredCatalogPath));

            EditorApplication.ExecuteMenuItem(PackageHubConstants.CatalogBuilderMenuPath);
        }

        private void EnqueueSingle(PackageHubPackageState state, PackageHubBatchAction action)
        {
            if (state == null)
                return;

            var selection = new List<PackageHubPackageState>(capacity: 1) { state };
            EnqueuePlan(PackageHubService.BuildPlan(action, selection));
        }

        private void EnqueuePlan(PackageHubOperationPlan plan)
        {
            if (plan == null || plan.IsEmpty)
            {
                ShowNotification(new GUIContent("No packages matched that action."));
                return;
            }

            PackageHubOperationController.Enqueue(plan);
        }

        private int CountPlanItems(PackageHubBatchAction action, IReadOnlyList<PackageHubPackageState> states)
        {
            var plan = PackageHubService.BuildPlan(action, states);
            if (plan == null || plan.IsEmpty)
                return 0;

            return action == PackageHubBatchAction.Remove ? plan.Removals.Length : plan.Additions.Length;
        }

        private List<PackageHubPackageState> GetVisibleStates()
        {
            var visibleStates = new List<PackageHubPackageState>(packageStates.Length);
            for (var i = 0; i < packageStates.Length; i++)
            {
                var state = packageStates[i];
                if (MatchesSearch(state))
                    visibleStates.Add(state);
            }

            return visibleStates;
        }

        private List<PackageHubPackageState> GetSelectedVisibleStates()
        {
            var selectedStates = new List<PackageHubPackageState>();
            var visibleStates = GetVisibleStates();
            for (var i = 0; i < visibleStates.Count; i++)
            {
                var state = visibleStates[i];
                if (IsSelected(state.Entry.packageName))
                    selectedStates.Add(state);
            }

            return selectedStates;
        }

        private List<PackageHubPackageState> GetInstalledStates()
        {
            var installedStates = new List<PackageHubPackageState>();
            for (var i = 0; i < packageStates.Length; i++)
            {
                if (packageStates[i].IsInstalled)
                    installedStates.Add(packageStates[i]);
            }

            return installedStates;
        }

        private bool MatchesSearch(PackageHubPackageState state)
        {
            if (state == null || string.IsNullOrWhiteSpace(searchText))
                return true;

            return ContainsIgnoreCase(state.Entry.displayName, searchText) ||
                   ContainsIgnoreCase(state.Entry.packageName, searchText) ||
                   ContainsIgnoreCase(state.Entry.group, searchText) ||
                   ContainsIgnoreCase(state.Entry.description, searchText);
        }

        private void SetSelectionByInstallationState(bool installed)
        {
            for (var i = 0; i < packageStates.Length; i++)
            {
                var state = packageStates[i];
                if (state.IsInstalled == installed && MatchesSearch(state))
                    selectionByPackageName[state.Entry.packageName] = true;
            }

            Repaint();
        }

        private void SetSelectionForVisiblePackages(bool isSelected)
        {
            for (var i = 0; i < packageStates.Length; i++)
            {
                var state = packageStates[i];
                if (MatchesSearch(state))
                    selectionByPackageName[state.Entry.packageName] = isSelected;
            }

            Repaint();
        }

        private bool IsSelected(string packageName) =>
            !string.IsNullOrWhiteSpace(packageName) &&
            selectionByPackageName.TryGetValue(packageName, out var isSelected) &&
            isSelected;

        private static bool ContainsIgnoreCase(string haystack, string needle) =>
            !string.IsNullOrWhiteSpace(haystack) &&
            !string.IsNullOrWhiteSpace(needle) &&
            haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

        private static GUIStyle ResolveSearchFieldStyle()
        {
            var style = GUI.skin?.FindStyle("ToolbarSearchTextField");
            if (style != null)
                return style;

            if (EditorStyles.toolbarTextField != null)
                return EditorStyles.toolbarTextField;

            return EditorStyles.textField;
        }

        internal static void RefreshAllOpenWindows()
        {
            var windows = Resources.FindObjectsOfTypeAll<PackageHubWindow>();
            for (var i = 0; i < windows.Length; i++)
                windows[i].RefreshCatalogAndStates();
        }
    }
}

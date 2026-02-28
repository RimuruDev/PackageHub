/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;

namespace AbyssMoth
{
    [InitializeOnLoad]
    internal static class PackageHubOperationController
    {
        private static readonly Queue<PackageHubOperationPlan> PendingPlans = new Queue<PackageHubOperationPlan>();

        private static AddAndRemoveRequest currentRequest;
        private static PackageHubOperationPlan currentPlan;
        private static string statusMessage = PackageHubConstants.ReadyMessage;

        static PackageHubOperationController() =>
            EditorApplication.update += Update;

        public static event Action StateChanged;

        public static bool HasPendingWork => currentRequest != null || PendingPlans.Count > 0;
        public static string StatusMessage => statusMessage;
        public static int PendingCount => PendingPlans.Count;

        public static void Enqueue(PackageHubOperationPlan plan)
        {
            if (plan == null || plan.IsEmpty)
                return;

            PendingPlans.Enqueue(plan);
            statusMessage = PendingPlans.Count == 1 && currentRequest == null
                ? $"Queued: {plan.Summary}"
                : $"Queued operations: {PendingPlans.Count}";

            NotifyStateChanged();
            TryStartNext();
        }

        private static void Update()
        {
            if (currentRequest == null)
            {
                TryStartNext();
                return;
            }

            if (!currentRequest.IsCompleted)
                return;

            if (currentRequest.Status == StatusCode.Success)
            {
                statusMessage = $"Completed: {currentPlan.Summary}";
            }
            else
            {
                statusMessage = string.Concat(
                    "Operation failed: ",
                    currentRequest.Error?.message ?? "Unknown Unity Package Manager error.");
            }

            currentPlan = null;
            currentRequest = null;
            NotifyStateChanged();
            TryStartNext();
        }

        private static void TryStartNext()
        {
            if (currentRequest != null || PendingPlans.Count == 0)
                return;

            currentPlan = PendingPlans.Dequeue();
            var additions = currentPlan.Additions.Length > 0 ? currentPlan.Additions : null;
            var removals = currentPlan.Removals.Length > 0 ? currentPlan.Removals : null;

            currentRequest = Client.AddAndRemove(additions, removals);
            statusMessage = $"Running: {currentPlan.Summary}";
            NotifyStateChanged();
        }

        private static void NotifyStateChanged() =>
            StateChanged?.Invoke();
    }
}

/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System;
using System.Collections.Generic;
using UnityEditor.PackageManager;

namespace AbyssMoth
{
    internal static class PackageHubUnityAdapter
    {
        internal static PackageHubInstalledPackage[] GetInstalledPackages()
        {
            var registeredPackages = PackageInfo.GetAllRegisteredPackages();
            if (registeredPackages == null || registeredPackages.Length == 0)
                return Array.Empty<PackageHubInstalledPackage>();

            var packages = new List<PackageHubInstalledPackage>(registeredPackages.Length);
            for (var i = 0; i < registeredPackages.Length; i++)
            {
                var packageInfo = registeredPackages[i];
                if (packageInfo == null || string.IsNullOrWhiteSpace(packageInfo.name))
                    continue;

                packages.Add(new PackageHubInstalledPackage(
                    packageInfo.name,
                    packageInfo.displayName,
                    packageInfo.version,
                    packageInfo.source.ToString()));
            }

            return packages.ToArray();
        }
    }
}

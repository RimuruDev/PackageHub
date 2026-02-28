/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System.Collections.Generic;
using NUnit.Framework;

namespace AbyssMoth.Tests
{
    public sealed class PackageHubServiceTests
    {
        [Test]
        public void NormalizeCatalog_SortsAbyssMothGroupFirst()
        {
            var catalog = new PackageHubCatalogFile
            {
                packages = new[]
                {
                    new PackageHubCatalogEntry
                    {
                        displayName = "External Tool",
                        packageName = "com.example.external",
                        installIdentifier = "https://example.com/external.git",
                        group = "RimuruDev Tools"
                    },
                    new PackageHubCatalogEntry
                    {
                        displayName = "Abyss Tool",
                        packageName = "com.abyssmoth.tool",
                        installIdentifier = "https://example.com/abyss.git",
                        group = "AbyssMoth"
                    }
                }
            };

            var normalized = PackageHubService.NormalizeCatalog(catalog);

            Assert.That(normalized.Length, Is.EqualTo(2));
            Assert.That(normalized[0].packageName, Is.EqualTo("com.abyssmoth.tool"));
        }

        [Test]
        public void BuildPlan_InstallSelected_UsesMissingPackagesOnly()
        {
            var states = new List<PackageHubPackageState>
            {
                CreateState(
                    packageName: "com.abyssmoth.one",
                    installIdentifier: "https://example.com/one.git",
                    installed: false),
                CreateState(
                    packageName: "com.abyssmoth.two",
                    installIdentifier: "https://example.com/two.git",
                    installed: true)
            };

            var plan = PackageHubService.BuildPlan(PackageHubBatchAction.Install, states);

            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.Additions, Is.EqualTo(new[] { "https://example.com/one.git" }));
            Assert.That(plan.Removals, Is.Empty);
        }

        [Test]
        public void BuildPlan_RemoveSelected_UsesInstalledPackageNamesOnly()
        {
            var states = new List<PackageHubPackageState>
            {
                CreateState(
                    packageName: "com.abyssmoth.one",
                    installIdentifier: "https://example.com/one.git",
                    installed: true),
                CreateState(
                    packageName: "com.abyssmoth.two",
                    installIdentifier: "https://example.com/two.git",
                    installed: false)
            };

            var plan = PackageHubService.BuildPlan(PackageHubBatchAction.Remove, states);

            Assert.That(plan, Is.Not.Null);
            Assert.That(plan.Removals, Is.EqualTo(new[] { "com.abyssmoth.one" }));
            Assert.That(plan.Additions, Is.Empty);
        }

        [Test]
        public void ParseCatalogJson_ReadsRegistryVersion()
        {
            const string json = "{ \"packages\": [ { \"displayName\": \"Json\", \"packageName\": \"com.unity.nuget.newtonsoft-json\", \"installIdentifier\": \"com.unity.nuget.newtonsoft-json@3.2.2\", \"group\": \"Unity\", \"sourceKind\": \"Registry\" } ] }";

            var entries = PackageHubCatalogLoader.ParseCatalogJson(json, out var warningMessage);
            var states = PackageHubService.BuildStates(entries, new Dictionary<string, PackageHubInstalledPackage>());

            Assert.That(warningMessage, Is.Empty);
            Assert.That(states.Length, Is.EqualTo(1));
            Assert.That(states[0].RequestedVersion, Is.EqualTo("3.2.2"));
        }

        private static PackageHubPackageState CreateState(
            string packageName,
            string installIdentifier,
            bool installed)
        {
            var entry = new PackageHubCatalogEntry
            {
                displayName = packageName,
                packageName = packageName,
                installIdentifier = installIdentifier,
                group = "AbyssMoth",
                sourceKind = "Git"
            };

            return new PackageHubPackageState(
                entry,
                PackageHubSourceKind.Git,
                installed ? new PackageHubInstalledPackage(packageName, packageName, "1.0.0", "Git") : null,
                string.Empty,
                installed ? "Installed" : "Not installed");
        }
    }
}

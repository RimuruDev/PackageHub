/*
 * Copyright (c) 2026 AbyssMoth
 * Author: RimuruDev
 * Licensed under the MIT License. See LICENSE in the package root for license information.
 */

using System.Collections.Generic;
using NUnit.Framework;

namespace AbyssMoth.Tests
{
    public sealed class PackageHubCatalogBuilderServiceTests
    {
        [Test]
        public void CreateDraftFromGitUrl_NormalizesGitHubRepositoryUrls()
        {
            var entry = PackageHubCatalogBuilderService.CreateDraftFromGitUrl(
                "https://github.com/RimuruDev/TMPFontReplacer.git",
                out var errorMessage);

            Assert.That(errorMessage, Is.Empty);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.installIdentifier, Is.EqualTo("https://github.com/RimuruDev/TMPFontReplacer.git"));
            Assert.That(entry.repositoryUrl, Is.EqualTo("https://github.com/RimuruDev/TMPFontReplacer"));
        }

        [Test]
        public void ValidateCatalog_RejectsDuplicateGitSources()
        {
            var entries = new List<PackageHubCatalogEntry>
            {
                new PackageHubCatalogEntry
                {
                    displayName = "One",
                    packageName = "com.example.one",
                    installIdentifier = "https://github.com/RimuruDev/TMPFontReplacer.git",
                    repositoryUrl = "https://github.com/RimuruDev/TMPFontReplacer",
                    group = "AbyssMoth",
                    sourceKind = "Git",
                    description = string.Empty
                },
                new PackageHubCatalogEntry
                {
                    displayName = "Two",
                    packageName = "com.example.two",
                    installIdentifier = "https://github.com/RimuruDev/TMPFontReplacer",
                    repositoryUrl = "https://github.com/RimuruDev/TMPFontReplacer/",
                    group = "AbyssMoth",
                    sourceKind = "Git",
                    description = string.Empty
                }
            };

            var isValid = PackageHubCatalogBuilderService.ValidateCatalog(entries, out var errorMessage);

            Assert.That(isValid, Is.False);
            Assert.That(errorMessage, Does.Contain("Duplicate package source"));
        }

        [Test]
        public void ValidateCatalog_RejectsSelfReference()
        {
            var entries = new List<PackageHubCatalogEntry>
            {
                new PackageHubCatalogEntry
                {
                    displayName = "Package Hub",
                    packageName = "com.abyssmoth.package-hub",
                    installIdentifier = "https://github.com/RimuruDev/PackageHub.git",
                    repositoryUrl = "https://github.com/RimuruDev/PackageHub",
                    group = "AbyssMoth",
                    sourceKind = "Git",
                    description = string.Empty
                }
            };

            var isValid = PackageHubCatalogBuilderService.ValidateCatalog(entries, out var errorMessage);

            Assert.That(isValid, Is.False);
            Assert.That(errorMessage, Does.Contain("cannot add itself"));
        }
    }
}

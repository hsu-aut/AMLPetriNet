using Xunit;

namespace PtMapper.Tests;

/// <summary>Tests that change the process-wide library addresses run alone.</summary>
[CollectionDefinition("LibraryLocations", DisableParallelization = true)]
public sealed class LibraryLocationsCollection { }

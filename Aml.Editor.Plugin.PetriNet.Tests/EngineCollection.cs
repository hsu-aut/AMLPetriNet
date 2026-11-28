using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>
/// Aml.Engine keeps a table of documents shared by all threads and is not safe to use from two
/// tests at once ("Collection was modified" in XDocumentWrapper.CheckReferences). Every test class
/// that loads or changes a CAEXDocument belongs to this collection, which runs one test at a time.
/// </summary>
[CollectionDefinition("Engine", DisableParallelization = true)]
public sealed class EngineCollection;

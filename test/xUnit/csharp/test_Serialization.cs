// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using Xunit;
using BindingFlags = System.Reflection.BindingFlags;

namespace PSTests.Parallel
{
    public static class SerializationTests
    {
        // This is a serialization test because it writes the module analysis cache to its binary
        // format and reads it back. Module discovery can succeed even when the cache is corrupt,
        // so test this round trip directly.
        [Theory]
        [InlineData("Cafe", "Get-Example", "Example")]
        [InlineData("Caf\u00e9", "Get-Example", "Example")]
        [InlineData("Cafe", "Get-\u6a21\u5757", "Example")]
        [InlineData("Cafe", "Get-Example", "Example\U00010400")]
        public static void TestModuleAnalysisCacheSerializerRoundTrip(string moduleName, string commandName, string typeName)
        {
            string modulePath = Path.Combine("Modules", moduleName + ".psm1");

            // The cache serializer only reads and writes file paths, so use a temporary file.
            string cachePath = Path.GetTempFileName();
            try
            {
                var cache = (AnalysisCacheData)Activator.CreateInstance(typeof(AnalysisCacheData), nonPublic: true);
                cache.LastReadTime = File.GetLastWriteTime(cachePath);
                cache.Entries = new()
                {
                    [modulePath] = new ModuleCacheEntry
                    {
                        ModulePath = modulePath,
                        Commands = new() { [commandName] = CommandTypes.Function },
                        TypesAnalyzed = true,

                        // PowerShell's Language.TypeAttributes, not System.Reflection.TypeAttributes.
                        Types = new() { [typeName] = TypeAttributes.Class },
                    },
                };

                // Serialize is private, so use reflection to write synchronously to an isolated file
                // instead of queuing a delayed save to the user's cache. Reflection is brittle: renaming
                // Serialize breaks this test at run time rather than compile time. We accept that rather
                // than widening production access only for testing. BindingFlags is aliased because
                // importing System.Reflection would make TypeAttributes ambiguous.
                typeof(AnalysisCacheData).GetMethod("Serialize", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(cache, new object[] { cachePath });

                var loaded = AnalysisCacheData.Deserialize(cachePath);
                var entries = loaded.Entries.ToArray();
                loaded.Entries.Clear(); // Prevent delayed cleanup from queuing a save for the synthetic path.
                var entry = Assert.Single(entries);
                Assert.Equal(modulePath, entry.Key);
                Assert.Equal(new KeyValuePair<string, CommandTypes>(commandName, CommandTypes.Function), Assert.Single(entry.Value.Commands));
                Assert.Equal(new KeyValuePair<string, TypeAttributes>(typeName, TypeAttributes.Class), Assert.Single(entry.Value.Types));
            }
            finally
            {
                File.Delete(cachePath);
            }
        }

        [Fact]
        public static void TestSerializerEnumerate()
        {
            var source = new List<object> { 1, 2, 3 };
            var expected = $"<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">{Environment.NewLine}  <I32>1</I32>{Environment.NewLine}  <I32>2</I32>{Environment.NewLine}  <I32>3</I32>{Environment.NewLine}</Objs>";
            var serialized = PSSerializer.Serialize(source, depth: 2, enumerate: true);
            Assert.Equal(expected, serialized);
            var deserialized = PSSerializer.Deserialize(serialized);
            Assert.IsType<object[]>(deserialized);
            var array = ((IEnumerable)deserialized).Cast<object>().ToArray();
            Assert.Equal(3, array.Length);
            Assert.Equal(1, array[0]);
            Assert.Equal(2, array[1]);
            Assert.Equal(3, array[2]);
        }

        [Fact]
        public static void TestSerializerWithoutEnumerate()
        {
            var listAssemblyDisplayName = System.Reflection.Assembly.GetAssembly(typeof(List<object>)).FullName;
            var source = new List<object> { 1, 2, 3 };
            var expected = $"<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">{Environment.NewLine}  <Obj RefId=\"0\">{Environment.NewLine}    <TN RefId=\"0\">{Environment.NewLine}      <T>System.Collections.Generic.List`1[[System.Object, {listAssemblyDisplayName}]]</T>{Environment.NewLine}      <T>System.Object</T>{Environment.NewLine}    </TN>{Environment.NewLine}    <LST>{Environment.NewLine}      <I32>1</I32>{Environment.NewLine}      <I32>2</I32>{Environment.NewLine}      <I32>3</I32>{Environment.NewLine}    </LST>{Environment.NewLine}  </Obj>{Environment.NewLine}</Objs>";
            var serialized = PSSerializer.Serialize(source, depth: 2, enumerate: false);
            Assert.Equal(expected, serialized);
            var deserialized = PSSerializer.Deserialize(serialized);
            Assert.IsType<PSObject>(deserialized);
            var baseObject = PSObject.AsPSObject(deserialized).BaseObject;
            Assert.IsType<ArrayList>(baseObject);
            var arrayList = (ArrayList)baseObject;
            Assert.Equal(3, arrayList.Count);
            Assert.Equal(1, arrayList[0]);
            Assert.Equal(2, arrayList[1]);
            Assert.Equal(3, arrayList[2]);
        }

        [Fact]
        public static void TestDeserializeDeepMemberSetThrowsXmlException()
        {
            const int depth = 60;
            var open = string.Concat(Enumerable.Range(0, depth).Select(i => $"<MS N=\"m{i}\">"));
            var close = string.Concat(Enumerable.Repeat("</MS>", depth));
            var clixml = $"<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\"><Obj RefId=\"0\">{open}<S N=\"leaf\">x</S>{close}</Obj></Objs>";

            Assert.Throws<System.Xml.XmlException>(() => PSSerializer.Deserialize(clixml));
        }

        [Fact]
        public static void TestDeserializeChainedObjectsWithMemberSetsRoundTrips()
        {
            const int chainLength = 30;
            var root = new PSObject();
            var current = root;
            for (int i = 0; i < chainLength; i++)
            {
                current.Properties.Add(new PSNoteProperty("Index", i));
                var next = new PSObject();
                current.Properties.Add(new PSNoteProperty("Next", next));
                current = next;
            }

            current.Properties.Add(new PSNoteProperty("Index", chainLength));

            var clixml = PSSerializer.Serialize(root, depth: chainLength + 2);
            var deserialized = Assert.IsType<PSObject>(PSSerializer.Deserialize(clixml));

            var node = deserialized;
            for (int i = 0; i < chainLength; i++)
            {
                Assert.Equal(i, node.Properties["Index"].Value);
                node = Assert.IsType<PSObject>(node.Properties["Next"].Value);
            }

            Assert.Equal(chainLength, node.Properties["Index"].Value);
        }

        [Fact]
        public static void TestDeserializeCyclicCustomControlRehydrationDoesNotStackOverflow()
        {
            var clixml = "<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">"
                + "<Obj RefId=\"0\">"
                + "<TN RefId=\"0\"><T>System.Management.Automation.CustomControl</T><T>System.Management.Automation.PSControl</T><T>System.Object</T></TN>"
                + "<Props>"
                + "<Obj N=\"GroupBy\" RefId=\"2\"><TN RefId=\"2\"><T>System.Management.Automation.PSControlGroupBy</T><T>System.Object</T></TN><Props><Ref N=\"CustomControl\" RefId=\"0\" /></Props></Obj>"
                + "<Obj N=\"Entries\" RefId=\"1\"><TN RefId=\"1\"><T>System.Collections.Generic.List`1[[System.Management.Automation.CustomControlEntry, System.Management.Automation]]</T><T>System.Object</T></TN><LST /></Obj>"
                + "</Props></Obj></Objs>";

            using var runspace = System.Management.Automation.Runspaces.RunspaceFactory.CreateRunspace();
            runspace.Open();
            var previous = System.Management.Automation.Runspaces.Runspace.DefaultRunspace;
            System.Management.Automation.Runspaces.Runspace.DefaultRunspace = runspace;
            try
            {
                var result = Assert.IsType<PSObject>(PSSerializer.Deserialize(clixml));
                var groupBy = Assert.IsType<PSObject>(result.Properties["GroupBy"].Value);
                Assert.Same(result, groupBy.Properties["CustomControl"].Value);

                // Verify thread-static active rehydration set was cleaned up by deserializing a valid CustomControl.
                var validControl = "<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">"
                    + "<Obj RefId=\"0\">"
                    + "<TN RefId=\"0\"><T>System.Management.Automation.CustomControl</T><T>System.Management.Automation.PSControl</T><T>System.Object</T></TN>"
                    + "<Props>"
                    + "<Obj N=\"Entries\" RefId=\"1\"><TN RefId=\"1\"><T>System.Collections.Generic.List`1[[System.Management.Automation.CustomControlEntry, System.Management.Automation]]</T><T>System.Object</T></TN><LST /></Obj>"
                    + "</Props></Obj></Objs>";
                Assert.NotNull(PSSerializer.Deserialize(validControl));
            }
            finally
            {
                System.Management.Automation.Runspaces.Runspace.DefaultRunspace = previous;
            }
        }

        [Fact]
        public static void TestDeserializeCyclicCustomItemFrameDoesNotStackOverflow()
        {
            var clixml = "<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">"
                + "<Obj RefId=\"0\">"
                + "<TN RefId=\"0\"><T>System.Management.Automation.CustomItemFrame</T><T>System.Management.Automation.CustomItemBase</T><T>System.Object</T></TN>"
                + "<Props>"
                + "<Obj N=\"CustomItems\" RefId=\"1\"><TN RefId=\"1\"><T>System.Collections.Generic.List`1[[System.Management.Automation.CustomItemBase, System.Management.Automation]]</T><T>System.Object</T></TN>"
                + "<LST><Ref RefId=\"0\" /></LST></Obj>"
                + "</Props></Obj></Objs>";

            using var runspace = System.Management.Automation.Runspaces.RunspaceFactory.CreateRunspace();
            runspace.Open();
            var previous = System.Management.Automation.Runspaces.Runspace.DefaultRunspace;
            System.Management.Automation.Runspaces.Runspace.DefaultRunspace = runspace;
            try
            {
                var result = Assert.IsType<PSObject>(PSSerializer.Deserialize(clixml));
                var items = Assert.IsType<PSObject>(result.Properties["CustomItems"].Value);
                Assert.Same(result, Assert.Single(((ArrayList)items.BaseObject).Cast<object>()));
            }
            finally
            {
                System.Management.Automation.Runspaces.Runspace.DefaultRunspace = previous;
            }
        }
    }
}

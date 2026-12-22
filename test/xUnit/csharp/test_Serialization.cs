// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Management.Automation.Runspaces;
using System.Net;
using System.Threading.Tasks;
using Microsoft.PowerShell;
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
        public static async Task TestWrappedDeserializerRehydratesWithTypeTableWithoutExecutionContext()
        {
            var expected = IPAddress.Parse("1.2.3.4");
            string cliXml = "#< CLIXML" + Environment.NewLine + PSSerializer.Serialize(expected);
            TypeTable typeTable = TypeTable.LoadDefaultTypeFiles();

            object deserialized = await Task.Run(() =>
            {
                Assert.Null(LocalPipeline.GetExecutionContextFromTLS());
                using var reader = new StringReader(cliXml);
                var wrapped = new WrappedDeserializer(WrappedDeserializer.DataFormat.XML, "Input", reader, typeTable);
                object result = wrapped.Deserialize();
                wrapped.End();
                return result;
            });

            Assert.Equal(expected, Assert.IsType<IPAddress>(PSObject.AsPSObject(deserialized).BaseObject));
        }

        [Fact]
        public static async Task TestBase64ToArgsConverterRehydratesWithoutExecutionContext()
        {
            var expected = IPAddress.Parse("1.2.3.4");
            string encodedArgs = StringToBase64Converter.StringToBase64String(PSSerializer.Serialize(new ArrayList { expected }));

            object[] decoded = await Task.Run(() =>
            {
                Assert.Null(LocalPipeline.GetExecutionContextFromTLS());
                return StringToBase64Converter.Base64ToArgsConverter(encodedArgs);
            });

            object arg = Assert.Single(decoded);
            Assert.Equal(expected, Assert.IsType<IPAddress>(PSObject.AsPSObject(arg).BaseObject));
        }
    }
}

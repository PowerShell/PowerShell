# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe ".NET Method Binding Tests" -tags CI {
    BeforeAll {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace CLRBindingTests;

public class TestClass
{
    public int Prop { get; }

    public TestClass(int value = 1)
    {
        Prop = value;
    }

    public static string StaticWithDefaultExpected() => StaticWithDefault();
    public static string StaticWithDefault(string value = "foo") => value;

    public static string StaticWithOptionalAndValueExpected() => StaticWithOptionalAndValue();
    public static string StaticWithOptionalAndValue([Optional, DefaultParameterValue("bar")] string value) => value;

    public static string StaticWithOptionalExpected() => StaticWithOptional();
    public static string StaticWithOptional([Optional] string value) => value;

    public static int PrimitiveTypeWithInDefault(in int value = default) => value;

    public static Guid ValueTypeWithInDefault(in Guid value = default) => value;

    public static string RefTypeWithInDefault(in string value = default) => value;

    public object InstanceWithDefaultExpected() => InstanceWithDefault();
    public object InstanceWithDefault(object value = null) => value;

    public object InstanceWithOptionalAndValueExpected() => InstanceWithOptionalAndValue();
    public object InstanceWithOptionalAndValue([Optional, DefaultParameterValue("foo")] object value) => value;

    public object InstanceWithOptionalExpected() => InstanceWithOptional();
    public object InstanceWithOptional([Optional] object value) => value;

    public string MultipleArgsWithDefaultExpected(string prefix) => MultipleArgsWithDefault(prefix);
    public string MultipleArgsWithDefault(string prefix, string extra = "abc") => $"{prefix}{extra}";

    public string MultipleArgsWithOptionalAndValueExpected(string prefix) => MultipleArgsWithOptionalAndValue(prefix);
    public string MultipleArgsWithOptionalAndValue(string prefix, [Optional, DefaultParameterValue("def")] string extra) => $"{prefix}{extra}";

    public string MultipleArgsWithOptionalExpected(string prefix) => MultipleArgsWithOptional(prefix);
    public string MultipleArgsWithOptional(string prefix, [Optional] string extra) => $"{prefix}{extra}";
}

public class TestClassCstorWithOptionalAndValue
{
    public int Prop { get; }

    public TestClassCstorWithOptionalAndValue([Optional, DefaultParameterValue(2)] int value)
    {
        Prop = value;
    }
}

public class TestClassCstorWithOptional
{
    public int Prop { get; }

    public TestClassCstorWithOptional([Optional] int value)
    {
        Prop = value;
    }
}
'@
    }

    It "Binds to constructor with default argument" {
        $c = [CLRBindingTests.TestClass]::new()
        $c.Prop | Should -Be 1
    }

    It "Binds to constructor with Optional with DefaultValue argument" {
        $c = [CLRBindingTests.TestClassCstorWithOptionalAndValue]::new()
        $c.Prop | Should -Be 2
    }

    It "Binds to constructor with Optional argument" {
        $c = [CLRBindingTests.TestClassCstorWithOptional]::new()
        $c.Prop | Should -Be 0
    }

    It "Binds to static method with default argument" {
        $expected = [CLRBindingTests.TestClass]::StaticWithDefaultExpected()
        $actual = [CLRBindingTests.TestClass]::StaticWithDefault()
        $actual | Should -Be $expected
    }

    It "Binds to static method with Optional with DefaultValue argument" {
        $expected = [CLRBindingTests.TestClass]::StaticWithOptionalAndValueExpected()
        $actual = [CLRBindingTests.TestClass]::StaticWithOptionalAndValue()
        $actual | Should -Be $expected
    }

    It "Binds to static method with Optional argument" {
        $expected = [CLRBindingTests.TestClass]::StaticWithOptionalExpected()
        $actual = [CLRBindingTests.TestClass]::StaticWithOptional()
        $actual | Should -Be $expected
    }

    It "Binds to static method with primitive type with in modifier and default argument" {
        $actual = [CLRBindingTests.TestClass]::PrimitiveTypeWithInDefault()
        $actual | Should -Be 0
    }

    It "Binds to static method with value type with in modifier and default argument" {
        $actual = [CLRBindingTests.TestClass]::ValueTypeWithInDefault()
        $actual | Should -Be ([Guid]::Empty)
    }

    It "Binds to static method with ref type with in modifier and default argument" {
        $actual = [CLRBindingTests.TestClass]::RefTypeWithInDefault()
        $null -eq $actual | Should -BeTrue
    }

    It "Binds to instance method with default argument" {
        $c = [CLRBindingTests.TestClass]::new()

        $expected = $c.InstanceWithDefaultExpected()
        $actual = $c.InstanceWithDefault()
        $actual | Should -Be $expected
    }

    It "Binds to instance method with Optional with DefaultValue argument" {
        $c = [CLRBindingTests.TestClass]::new()

        $expected = $c.InstanceWithOptionalAndValueExpected()
        $actual = $c.InstanceWithOptionalAndValue()
        $actual | Should -Be $expected
    }

    It "Binds to instance method with Optional argument" {
        $c = [CLRBindingTests.TestClass]::new()

        $expected = $c.InstanceWithOptionalExpected()
        $actual = $c.InstanceWithOptional()
        $actual | Should -Be $expected
    }

    It "Binds to instance method with normal arg and default argument" {
        $c = [CLRBindingTests.TestClass]::new()

        $expected = $c.MultipleArgsWithDefaultExpected("prefix")
        $actual = $c.MultipleArgsWithDefault("prefix")
        $actual | Should -Be $expected
    }

    It "Binds to instance method with Optional with normal arg and DefaultValue argument" {
        $c = [CLRBindingTests.TestClass]::new()

        $expected = $c.MultipleArgsWithOptionalAndValueExpected("prefix")
        $actual = $c.MultipleArgsWithOptionalAndValue("prefix")
        $actual | Should -Be $expected
    }

    It "Binds to instance method with normal arg and Optional argument" {
        $c = [CLRBindingTests.TestClass]::new()

        $expected = $c.MultipleArgsWithOptionalExpected("prefix")
        $actual = $c.MultipleArgsWithOptional("prefix")
        $actual | Should -Be $expected
    }
}

Describe ".NET Interface Property Binding Tests" -tags CI {
    BeforeAll {
        Add-Type -TypeDefinition @'
using System.Collections;

namespace CLRBindingTests;

public interface IPropBase
{
    int BaseOnly { get; }
    int Shadowed { get; }
    int ReadOnlyProp { get; }
}

public interface IPropMid : IPropBase
{
    new int Shadowed { get; }
}

public interface IPropLeaf : IPropMid
{
    int ReadWriteProp { get; set; }
}

public interface IPropOther
{
    int Shared { get; }
}

public interface IPropGeneric<T>
{
    T Value { get; set; }
}

public class PropImpl : IPropLeaf, IPropOther, IPropGeneric<string>
{
    private int _readWrite = 20;
    private string _genericValue = "interface";

    public int BaseOnly => 1;
    public int Shadowed => 1;
    public int ReadOnlyProp { get; set; } = 1;
    public int ReadWriteProp { get; set; } = 10;
    public int Shared => 1;
    public int OnlyOnClass => 99;
    public string Value { get; set; } = "class";

    int IPropBase.BaseOnly => 2;
    int IPropBase.Shadowed => 2;
    int IPropBase.ReadOnlyProp => 2;
    int IPropMid.Shadowed => 3;
    int IPropLeaf.ReadWriteProp
    {
        get => _readWrite;
        set => _readWrite = value;
    }
    int IPropOther.Shared => 4;
    string IPropGeneric<string>.Value
    {
        get => _genericValue;
        set => _genericValue = value;
    }
}

public struct StructPropImpl : IPropBase
{
    public int BaseOnly => 1;
    public int Shadowed => 1;
    public int ReadOnlyProp => 1;

    int IPropBase.BaseOnly => 2;
    int IPropBase.Shadowed => 3;
    int IPropBase.ReadOnlyProp => 4;
}

public class DictPropImpl : Hashtable, IPropLeaf
{
    private int _readWrite = 50;

    int IPropBase.BaseOnly => 2;
    int IPropBase.Shadowed => 3;
    int IPropBase.ReadOnlyProp => 4;
    int IPropMid.Shadowed => 5;
    int IPropLeaf.ReadWriteProp
    {
        get => _readWrite;
        set => _readWrite = value;
    }
}

public interface ICovariantProp<out T>
{
    T Value { get; }
}

public interface ICombinedCovariantProp : ICovariantProp<object>, ICovariantProp<string>
{
}

public class CombinedCovariantPropImpl : ICombinedCovariantProp
{
    public string Value => "class";
    object ICovariantProp<object>.Value => "object";
    string ICovariantProp<string>.Value => "string";
}
'@
    }

    It "Binds explicit interface property getter when cast to interface" {
        $obj = [CLRBindingTests.PropImpl]::new()
        $propName = 'BaseOnly'

        $obj.BaseOnly | Should -Be 1
        ([CLRBindingTests.IPropBase]$obj).BaseOnly | Should -Be 2
        ([CLRBindingTests.IPropBase]$obj).baseonly | Should -Be 2
        ([CLRBindingTests.IPropBase]$obj)?.BaseOnly | Should -Be 2
        ([CLRBindingTests.IPropBase]$obj).$propName | Should -Be 2
        ([CLRBindingTests.IPropOther]$obj).Shared | Should -Be 4
        ([CLRBindingTests.IPropBase]$obj).OnlyOnClass | Should -Be 99
    }

    It "Resolves inherited and shadowed interface properties" {
        $obj = [CLRBindingTests.PropImpl]::new()

        $obj.Shadowed | Should -Be 1
        ([CLRBindingTests.IPropBase]$obj).Shadowed | Should -Be 2
        ([CLRBindingTests.IPropMid]$obj).Shadowed | Should -Be 3
        ([CLRBindingTests.IPropLeaf]$obj).Shadowed | Should -Be 3
        ([CLRBindingTests.IPropLeaf]$obj).BaseOnly | Should -Be 2
    }

    It "Binds explicit interface property setter and compound assignment" {
        $obj = [CLRBindingTests.PropImpl]::new()
        $propName = 'ReadWriteProp'

        ([CLRBindingTests.IPropLeaf]$obj).ReadWriteProp | Should -Be 20
        ([CLRBindingTests.IPropLeaf]$obj).ReadWriteProp = 42
        ([CLRBindingTests.IPropLeaf]$obj).ReadWriteProp | Should -Be 42
        $obj.ReadWriteProp | Should -Be 10

        ([CLRBindingTests.IPropLeaf]$obj).ReadWriteProp += 8
        ([CLRBindingTests.IPropLeaf]$obj).ReadWriteProp | Should -Be 50
        $obj.ReadWriteProp | Should -Be 10

        ([CLRBindingTests.IPropLeaf]$obj).$propName = 77
        ([CLRBindingTests.IPropLeaf]$obj).$propName | Should -Be 77
        $obj.ReadWriteProp | Should -Be 10
    }

    It "Enforces read-only interface property even when class property is settable" {
        $obj = [CLRBindingTests.PropImpl]::new()

        $obj.ReadOnlyProp = 5
        $obj.ReadOnlyProp | Should -Be 5
        ([CLRBindingTests.IPropBase]$obj).ReadOnlyProp | Should -Be 2
        { ([CLRBindingTests.IPropBase]$obj).ReadOnlyProp = 6 } | Should -Throw -ErrorId 'PropertyAssignmentException'
    }

    It "Binds explicit interface properties on structs, generic interfaces, and dictionaries" {
        $s = [CLRBindingTests.StructPropImpl]::new()
        $s.BaseOnly | Should -Be 1
        ([CLRBindingTests.IPropBase]$s).BaseOnly | Should -Be 2

        $obj = [CLRBindingTests.PropImpl]::new()
        $obj.Value | Should -Be 'class'
        ([CLRBindingTests.IPropGeneric[string]]$obj).Value | Should -Be 'interface'
        ([CLRBindingTests.IPropGeneric[string]]$obj).Value = 'updated'
        ([CLRBindingTests.IPropGeneric[string]]$obj).Value | Should -Be 'updated'
        $obj.Value | Should -Be 'class'

        $dict = [CLRBindingTests.DictPropImpl]::new()
        $dict['ReadWriteProp'] = 999
        $dict.ReadWriteProp | Should -Be 999
        ([CLRBindingTests.IPropLeaf]$dict).ReadWriteProp | Should -Be 50
        ([CLRBindingTests.IPropLeaf]$dict).ReadWriteProp = 60
        ([CLRBindingTests.IPropLeaf]$dict).ReadWriteProp | Should -Be 60
        $dict['ReadWriteProp'] | Should -Be 999
    }

    It "Preserves dictionary indexing for non-string dynamic keys on interface-cast dictionaries" {
        $h = @{}
        $key = [System.Text.StringBuilder]::new('Count')
        ([System.Collections.IDictionary]$h).$key = 42
        $h[$key] | Should -Be 42
        ([System.Collections.IDictionary]$h).$key | Should -Be 42
    }

    It "Treats covariant constructed base interfaces as ambiguous rather than hiding" {
        $obj = [CLRBindingTests.CombinedCovariantPropImpl]::new()

        ([CLRBindingTests.ICovariantProp[object]]$obj).Value | Should -Be 'object'
        ([CLRBindingTests.ICovariantProp[string]]$obj).Value | Should -Be 'string'
        ([CLRBindingTests.ICombinedCovariantProp]$obj).Value | Should -Be 'class'
    }

    It "Binds an explicit interface property when Add-Type and the cast are in the same script" {
        $result = Invoke-Expression @'
Add-Type -TypeDefinition @"
public interface ISameBatchProp28617 {
    int Prop { get; set; }
}
public class SameBatchProp28617 : ISameBatchProp28617 {
    private int _prop = 2;
    public int Prop { get; set; } = 1;
    int ISameBatchProp28617.Prop { get => _prop; set => _prop = value; }
}
"@
$obj = [SameBatchProp28617]::new()
$before = @($obj.Prop, ([ISameBatchProp28617]$obj).Prop)
([ISameBatchProp28617]$obj).Prop = 7
$after = @($obj.Prop, ([ISameBatchProp28617]$obj).Prop)
@($before, $after)
'@
        $result[0][0] | Should -Be 1
        $result[0][1] | Should -Be 2
        $result[1][0] | Should -Be 1
        $result[1][1] | Should -Be 7
    }

    It "Binds the same short interface name under different namespaces to each interface property" {
        $firstPath = Join-Path $TestDrive 'ns-a-prop-28617.ps1'
        $secondPath = Join-Path $TestDrive 'ns-b-prop-28617.ps1'
        Set-Content -LiteralPath $firstPath -Value @'
using namespace NsAProp28617
Add-Type -TypeDefinition @"
namespace NsAProp28617 {
    public interface IFaceProp28617 { int Prop { get; } }
    public class ImplA28617 : IFaceProp28617 {
        public int Prop => 1;
        int IFaceProp28617.Prop => 2;
    }
}
"@
([IFaceProp28617][ImplA28617]::new()).Prop
'@
        Set-Content -LiteralPath $secondPath -Value @'
using namespace NsBProp28617
Add-Type -TypeDefinition @"
namespace NsBProp28617 {
    public interface IFaceProp28617 { int Prop { get; } }
    public class ImplB28617 : IFaceProp28617 {
        public int Prop => 3;
        int IFaceProp28617.Prop => 4;
    }
}
"@
([IFaceProp28617][ImplB28617]::new()).Prop
'@
        & $firstPath | Should -Be 2
        & $secondPath | Should -Be 4
    }
}

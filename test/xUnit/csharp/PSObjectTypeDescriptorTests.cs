// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Management.Automation;
using Xunit;

namespace PSTests.Parallel
{
    public class PSObjectTypeDescriptorTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NotePropertyRoundTripSupportsBothComponentForms(bool useDescriptor)
        {
            var (instance, descriptor, property) = CreateNotePropertyDescriptor();
            object component = useDescriptor ? descriptor : instance;
            int changes = 0;
            object sender = null;
            property.AddValueChanged(component, (s, _) =>
            {
                changes++;
                sender = s;
            });

            Assert.Equal(7, property.GetValue(component));
            property.SetValue(component, 9);

            Assert.Equal(9, instance.Properties["Answer"].Value);
            Assert.Equal(9, property.GetValue(component));
            Assert.Equal(1, changes);
            Assert.Same(component, sender);
            Assert.Same(instance, descriptor.GetPropertyOwner(property));
            Assert.False(property.IsReadOnly);
            Assert.Equal(typeof(PSObject), property.ComponentType);
            Assert.Equal(typeof(object), property.PropertyType);
            Assert.False(property.CanResetValue(component));
            property.ResetValue(component);
            Assert.Equal(9, property.GetValue(component));
            Assert.True(property.ShouldSerializeValue(component));
        }

        [Fact]
        public void AdaptedPropertiesRespectAttributesAndAccessors()
        {
            var descriptor = new PSObjectTypeDescriptor(new PSObject(new DescriptorFixture()));
            PropertyDescriptorCollection properties = descriptor.GetProperties(new Attribute[] { BrowsableAttribute.Yes });

            Assert.NotNull(properties["Value"]);
            Assert.Equal(typeof(int), properties["Value"].PropertyType);
            Assert.True(properties["Value"].Attributes.Contains(BrowsableAttribute.Yes));
            Assert.False(properties["Value"].IsReadOnly);
            Assert.True(properties["ReadOnly"].IsReadOnly);
            Assert.Equal(42, properties["ReadOnly"].GetValue(descriptor));
            Assert.Null(properties["Hidden"]);
            Assert.Null(properties["WriteOnly"]);
            Assert.NotNull(descriptor.GetProperties()["Hidden"]);
            Assert.Null(descriptor.GetProperties()["WriteOnly"]);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void ProviderForwardsAccessFailuresAndAllowsRecovery(bool getting, bool suppress)
        {
            var fixture = new DescriptorFixture();
            var instance = new PSObject(fixture);
            var provider = new PSObjectTypeDescriptionProvider();
            Exception reported = null;
            object sender = null;
            bool? initiallyThrows = null;
            object initialReplacement = "unset";
            provider.GettingValueException += (s, e) =>
            {
                sender = s;
                reported = e.Exception;
                initiallyThrows = e.ShouldThrow;
                initialReplacement = e.ValueReplacement;
                e.ShouldThrow = !suppress;
                e.ValueReplacement = "replacement";
            };
            provider.SettingValueException += (s, e) =>
            {
                sender = s;
                reported = e.Exception;
                initiallyThrows = e.ShouldThrow;
                e.ShouldThrow = !suppress;
            };
            ICustomTypeDescriptor descriptor = provider.GetTypeDescriptor(typeof(PSObject), instance);
            PropertyDescriptor property = descriptor.GetProperties()["Failing"];
            Exception thrown = null;

            if (suppress)
            {
                if (getting)
                {
                    Assert.Equal("replacement", property.GetValue(instance));
                }
                else
                {
                    property.SetValue(instance, 8);
                    Assert.Equal(7, fixture.Value);
                }
            }
            else
            {
                thrown = getting
                    ? Assert.ThrowsAny<ExtendedTypeSystemException>(() => property.GetValue(instance))
                    : Assert.ThrowsAny<ExtendedTypeSystemException>(() => property.SetValue(instance, 8));
            }

            Assert.Same(property, sender);
            Assert.True(initiallyThrows);
            Assert.IsAssignableFrom<ExtendedTypeSystemException>(reported);
            Assert.Contains("fixture", reported.Message);
            if (!suppress)
            {
                Assert.Same(thrown, reported);
            }

            if (getting)
            {
                Assert.Null(initialReplacement);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RemovedPropertiesReportAccessSpecificErrors(bool getting)
        {
            var (instance, _, property) = CreateNotePropertyDescriptor();
            instance.Properties.Remove("Answer");

            ExtendedTypeSystemException error = getting
                ? Assert.Throws<ExtendedTypeSystemException>(() => property.GetValue(instance))
                : Assert.Throws<ExtendedTypeSystemException>(() => property.SetValue(instance, 8));

            Assert.Equal(
                getting ? "PropertyNotFoundInPropertyDescriptorGetValue" : "PropertyNotFoundInPropertyDescriptorSetValue",
                error.ErrorRecord.FullyQualifiedErrorId);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DescriptorHandlersCanRecoverFromRemovedProperties(bool getting)
        {
            var instance = new PSObject();
            instance.Properties.Add(new PSNoteProperty("Answer", 7));
            var descriptor = new PSObjectTypeDescriptor(instance);
            Exception reported = null;
            descriptor.GettingValueException += (_, e) =>
            {
                reported = e.Exception;
                e.ShouldThrow = false;
                e.ValueReplacement = 42;
            };
            descriptor.SettingValueException += (_, e) =>
            {
                reported = e.Exception;
                e.ShouldThrow = false;
            };
            PropertyDescriptor property = descriptor.GetProperties()["Answer"];
            instance.Properties.Remove("Answer");

            if (getting)
            {
                Assert.Equal(42, property.GetValue(descriptor));
            }
            else
            {
                property.SetValue(descriptor, 8);
                Assert.Null(instance.Properties["Answer"]);
            }

            Assert.IsType<ExtendedTypeSystemException>(reported);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void PropertyAccessRejectsInvalidComponents(bool getting, bool wrongType)
        {
            var (_, _, property) = CreateNotePropertyDescriptor();
            object component = wrongType ? new object() : null;
            Action access = getting ? () => property.GetValue(component) : () => property.SetValue(component, 8);

            if (wrongType)
            {
                Assert.Equal("component", Assert.Throws<PSArgumentException>(access).ParamName);
            }
            else
            {
                Assert.Equal("component", Assert.Throws<PSArgumentNullException>(access).ParamName);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ProviderReturnsSafeEmptyMetadataWithoutAPSObject(bool wrongType)
        {
            var provider = new PSObjectTypeDescriptionProvider();
            object component = wrongType ? new object() : null;
            var descriptor = Assert.IsType<PSObjectTypeDescriptor>(provider.GetTypeDescriptor(typeof(PSObject), component));

            Assert.Null(descriptor.Instance);
            Assert.Empty(descriptor.GetProperties());
            Assert.Empty(descriptor.GetProperties(new Attribute[] { BrowsableAttribute.Yes }));
            Assert.Empty(descriptor.GetEvents());
            Assert.Null(descriptor.GetEvents(new Attribute[] { BrowsableAttribute.Yes }));
            Assert.Empty(descriptor.GetAttributes());
            Assert.Null(descriptor.GetClassName());
            Assert.Null(descriptor.GetComponentName());
            Assert.Null(descriptor.GetDefaultProperty());
            Assert.Null(descriptor.GetDefaultEvent());
            Assert.Null(descriptor.GetEditor(typeof(object)));
            Assert.Null(descriptor.GetPropertyOwner(null));
            Assert.NotNull(descriptor.GetConverter());
        }

        [Fact]
        public void DescriptorEqualityAndHashingFollowTheWrappedInstance()
        {
            var fixture = new DescriptorFixture();
            var first = new PSObjectTypeDescriptor(new PSObject(fixture));
            var second = new PSObjectTypeDescriptor(new PSObject(fixture));
            var empty = new PSObjectTypeDescriptor(null);

            Assert.Equal(first, second);
            Assert.Equal(first.GetHashCode(), second.GetHashCode());
            Assert.NotEqual(first, new PSObjectTypeDescriptor(new PSObject(new DescriptorFixture())));
            Assert.False(first.Equals(fixture));
            Assert.NotEqual(first, empty);
            Assert.True(empty.Equals(empty));
            Assert.NotEqual(empty, new PSObjectTypeDescriptor(null));
            var emptyDescriptors = new HashSet<PSObjectTypeDescriptor> { empty, new PSObjectTypeDescriptor(null) };
            Assert.Equal(2, emptyDescriptors.Count);
            Assert.Contains(empty, emptyDescriptors);
            Assert.DoesNotContain(new PSObjectTypeDescriptor(null), emptyDescriptors);
        }

        [Theory]
        [InlineData(null, "Value")]
        [InlineData("hIdDeN", "Hidden")]
        [InlineData("extra", "Extra")]
        [InlineData("Missing", null)]
        public void StandardMembersOverrideTheDefaultPropertyAttribute(string configured, string expected)
        {
            var instance = new PSObject(new DescriptorFixture());
            instance.Properties.Add(new PSNoteProperty("Extra", "value"));
            if (configured != null)
            {
                instance.Members.Add(new PSMemberSet("PSStandardMembers", new PSMemberInfo[]
                {
                    new PSNoteProperty("DefaultDisplayProperty", configured),
                }));
            }

            PropertyDescriptor property = new PSObjectTypeDescriptor(instance).GetDefaultProperty();

            Assert.Equal(expected, property?.Name);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MetadataUsesTheUnwrappedBaseObject(bool nested)
        {
            var fixture = new DescriptorFixture();
            var instance = new PSObject(fixture);
            var descriptor = new PSObjectTypeDescriptor(nested ? new PSObject(instance) : instance);

            Assert.Equal(TypeDescriptor.GetClassName(fixture), descriptor.GetClassName());
            Assert.Equal(TypeDescriptor.GetComponentName(fixture), descriptor.GetComponentName());
            Assert.Equal("Changed", descriptor.GetDefaultEvent().Name);
            Assert.NotNull(descriptor.GetEvents()["Changed"]);
            Assert.NotNull(descriptor.GetEvents(new Attribute[] { BrowsableAttribute.Yes })["Changed"]);
            Assert.True(descriptor.GetAttributes().Contains(new DefaultPropertyAttribute("Value")));
            Assert.IsType<ExpandableObjectConverter>(descriptor.GetConverter());
            Assert.Equal(TypeDescriptor.GetEditor(fixture, typeof(object)), descriptor.GetEditor(typeof(object)));
        }

        private static (PSObject Instance, PSObjectTypeDescriptor Descriptor, PropertyDescriptor Property) CreateNotePropertyDescriptor()
        {
            var instance = new PSObject();
            instance.Properties.Add(new PSNoteProperty("Answer", 7));
            var descriptor = new PSObjectTypeDescriptor(instance);
            return (instance, descriptor, descriptor.GetProperties()["Answer"]);
        }

        [DefaultProperty("Value")]
        [DefaultEvent("Changed")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public sealed class DescriptorFixture
        {
            private int _value = 7;

            public event EventHandler Changed;

            [Browsable(true)]
            public int Value
            {
                get => _value;
                set
                {
                    _value = value;
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }

            [Browsable(true)]
            public int ReadOnly => 42;

            [Browsable(false)]
            public string Hidden => "hidden";

            public int WriteOnly
            {
                set => _value = value;
            }

            [Browsable(false)]
            public int Failing
            {
                get => throw new InvalidOperationException("Cannot get fixture value");
                set => throw new InvalidOperationException("Cannot set fixture value");
            }
        }
    }
}

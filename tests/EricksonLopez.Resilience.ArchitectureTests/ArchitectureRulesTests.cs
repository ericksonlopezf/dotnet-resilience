// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AwesomeAssertions;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Polly.Adapters;
using Xunit;

namespace EricksonLopez.Resilience.ArchitectureTests;

public sealed class ArchitectureRulesTests
{
    private static readonly Assembly AbstractionsAssembly = typeof(IResilienceExecutor).Assembly;
    private static readonly Assembly CoreAssembly = typeof(ResiliencePipelineBuilder).Assembly;
    private static readonly Assembly PollyAdapterAssembly = typeof(PollyResiliencePipeline).Assembly;
    private static readonly Assembly DependencyInjectionAssembly = typeof(ResilienceServiceCollectionExtensions).Assembly;
    private static readonly Assembly MediatorAssembly = typeof(ResiliencePipelineBehavior<,>).Assembly;
    private static readonly Assembly OpenTelemetryAssembly = typeof(ResilienceMeter).Assembly;
    private static readonly Assembly AspNetCoreAssembly = typeof(ResilienceDelegatingHandler).Assembly;

    [Fact]
    public void Abstractions_MustNotReference_Polly()
    {
        var referenced = AbstractionsAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotContain(name => name.Contains("Polly", StringComparison.OrdinalIgnoreCase),
            "Resilience.Abstractions must be completely decoupled from Polly.");
    }

    [Fact]
    public void Abstractions_MustNotReference_AspNetCore()
    {
        var referenced = AbstractionsAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotContain(name => name.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase),
            "Resilience.Abstractions must not depend on ASP.NET Core.");
    }

    [Fact]
    public void Abstractions_MustNotReference_CoreOrInfrastructureAssemblies()
    {
        var referenced = AbstractionsAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotContain("EricksonLopez.Resilience");
        referenced.Should().NotContain("EricksonLopez.Resilience.Polly");
        referenced.Should().NotContain("EricksonLopez.Resilience.DependencyInjection");
        referenced.Should().NotContain("EricksonLopez.Resilience.Mediator");
        referenced.Should().NotContain("EricksonLopez.Resilience.OpenTelemetry");
        referenced.Should().NotContain("EricksonLopez.Resilience.AspNetCore");
    }

    [Fact]
    public void Core_MustNotReference_Polly()
    {
        var referenced = CoreAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotContain(name => name.Contains("Polly", StringComparison.OrdinalIgnoreCase),
            "Resilience Core must be completely decoupled from Polly.");
    }

    [Fact]
    public void Core_MustNotReference_AspNetCore()
    {
        var referenced = CoreAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotContain(name => name.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase),
            "Resilience Core must not depend on ASP.NET Core.");
    }

    [Fact]
    public void Core_MustNotReference_IntegrationOrInfrastructureAssemblies()
    {
        var referenced = CoreAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotContain("EricksonLopez.Resilience.Polly");
        referenced.Should().NotContain("EricksonLopez.Resilience.DependencyInjection");
        referenced.Should().NotContain("EricksonLopez.Resilience.Mediator");
        referenced.Should().NotContain("EricksonLopez.Resilience.OpenTelemetry");
        referenced.Should().NotContain("EricksonLopez.Resilience.AspNetCore");
    }

    [Fact]
    public void PollyAdapter_IsTheOnlyResilienceAssembly_ReferencingPolly()
    {
        var referenced = PollyAdapterAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().Contain(name => name.Contains("Polly", StringComparison.OrdinalIgnoreCase),
            "Resilience.Polly is the dedicated infrastructure adapter referencing Polly.");

        var nonPollyAssemblies = new[]
        {
            AbstractionsAssembly,
            CoreAssembly,
            DependencyInjectionAssembly,
            MediatorAssembly,
            OpenTelemetryAssembly,
            AspNetCoreAssembly
        };

        foreach (var assembly in nonPollyAssemblies)
        {
            var refs = assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
            refs.Should().NotContain(
                name => name.Equals("Polly", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Polly.Core", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Polly.RateLimiting", StringComparison.OrdinalIgnoreCase),
                $"{assembly.GetName().Name} must not directly reference Polly packages.");
        }
    }

    [Fact]
    public void MediatorIntegration_MustOnlyDependOn_AbstractionsAndMediator()
    {
        var referenced = MediatorAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().Contain("EricksonLopez.Resilience.Abstractions");
        referenced.Should().NotContain("EricksonLopez.Resilience.Polly");
        referenced.Should().NotContain("EricksonLopez.Resilience.AspNetCore");
        referenced.Should().NotContain("EricksonLopez.Resilience.OpenTelemetry");
    }

    [Fact]
    public void OpenTelemetryIntegration_MustNotReference_PollyOrAspNetCoreOrMediator()
    {
        var referenced = OpenTelemetryAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().Contain("EricksonLopez.Resilience.Abstractions");
        referenced.Should().NotContain("EricksonLopez.Resilience.Polly");
        referenced.Should().NotContain("EricksonLopez.Resilience.AspNetCore");
        referenced.Should().NotContain("EricksonLopez.Resilience.Mediator");
    }

    [Fact]
    public void AspNetCoreIntegration_MustNotReference_PollyOrMediatorOrOpenTelemetry()
    {
        var referenced = AspNetCoreAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().Contain("EricksonLopez.Resilience.Abstractions");
        referenced.Should().NotContain("EricksonLopez.Resilience.Polly");
        referenced.Should().NotContain("EricksonLopez.Resilience.Mediator");
        referenced.Should().NotContain("EricksonLopez.Resilience.OpenTelemetry");
    }

    [Fact]
    public void DependencyInjection_MustNotReference_AspNetCoreOrMediatorOrOpenTelemetry()
    {
        var referenced = DependencyInjectionAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().Contain("EricksonLopez.Resilience.Abstractions");
        referenced.Should().Contain("EricksonLopez.Resilience");
        referenced.Should().Contain("EricksonLopez.Resilience.Polly");
        referenced.Should().NotContain("EricksonLopez.Resilience.AspNetCore");
        referenced.Should().NotContain("EricksonLopez.Resilience.Mediator");
        referenced.Should().NotContain("EricksonLopez.Resilience.OpenTelemetry");
    }

    [Fact]
    public void AllPublicTypes_InAbstractions_AreProperlyStructured()
    {
        var publicTypes = AbstractionsAssembly.GetExportedTypes();
        publicTypes.Should().NotBeEmpty();

        var violatingTypes = publicTypes
            .Where(type => HasDependencyOnNamespace(type, "Polly"))
            .Select(type => type.FullName ?? type.Name)
            .ToList();

        violatingTypes.Should().BeEmpty("No public type in Abstractions may have Polly dependencies.");
    }

    [Fact]
    public void Inv07_NoPublicSignatureOutsidePollyAdapter_ExposesPollyTypes()
    {
        var guardedAssemblies = new[]
        {
            AbstractionsAssembly,
            CoreAssembly,
            DependencyInjectionAssembly,
            MediatorAssembly,
            OpenTelemetryAssembly,
            AspNetCoreAssembly
        };

        foreach (var assembly in guardedAssemblies)
        {
            foreach (var type in assembly.GetExportedTypes())
            {
                (type.BaseType?.Namespace ?? string.Empty).Should().NotStartWith("Polly",
                    $"{type.FullName} base type must not leak Polly.");

                foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                {
                    (prop.PropertyType.Namespace ?? string.Empty).Should().NotStartWith("Polly",
                        $"{type.FullName}.{prop.Name} must not leak Polly types.");
                }

                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    (method.ReturnType.Namespace ?? string.Empty).Should().NotStartWith("Polly",
                        $"{type.FullName}.{method.Name} return type must not leak Polly types.");

                    foreach (var param in method.GetParameters())
                    {
                        (param.ParameterType.Namespace ?? string.Empty).Should().NotStartWith("Polly",
                            $"{type.FullName}.{method.Name}({param.Name}) must not leak Polly types.");
                    }
                }
            }
        }
    }

    [Fact]
    public void Inv08_AllProductionAssemblies_ProhibitSynchronousExecuteMethods()
    {
        var allAssemblies = new[]
        {
            AbstractionsAssembly,
            CoreAssembly,
            PollyAdapterAssembly,
            DependencyInjectionAssembly,
            MediatorAssembly,
            OpenTelemetryAssembly,
            AspNetCoreAssembly
        };

        foreach (var assembly in allAssemblies)
        {
            foreach (var type in assembly.GetTypes())
            {
                var syncExecuteMethods = type
                    .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Where(m => string.Equals(m.Name, "Execute", StringComparison.Ordinal))
                    .ToList();

                syncExecuteMethods.Should().BeEmpty(
                    $"ADR-006 prohibits synchronous Execute methods, violated on {type.FullName} in {assembly.GetName().Name}.");
            }
        }
    }

    [Fact]
    public void ConcreteProductionClasses_NotDesignedForInheritance_MustBeSealed()
    {
        var allAssemblies = new[]
        {
            AbstractionsAssembly,
            CoreAssembly,
            PollyAdapterAssembly,
            DependencyInjectionAssembly,
            MediatorAssembly,
            OpenTelemetryAssembly,
            AspNetCoreAssembly
        };

        var allowedBaseClasses = new[]
        {
            typeof(Exceptions.ResilienceException),
            typeof(Options.HedgingStrategyOptions)
        };

        foreach (var assembly in allAssemblies)
        {
            var unsealedClasses = assembly.GetExportedTypes()
                .Where(t => t.IsClass && !t.IsAbstract && !t.IsSealed && !allowedBaseClasses.Contains(t))
                .ToList();

            unsealedClasses.Should().BeEmpty(
                $"All exported concrete leaf classes in {assembly.GetName().Name} must be sealed.");
        }
    }

    private static bool HasDependencyOnNamespace(Type rootType, string namespacePrefix)
    {
        var visited = new HashSet<Type>();
        return InspectType(rootType, rootType.Assembly, namespacePrefix, visited);
    }

    private static bool MatchesNamespacePrefix(Type type, string namespacePrefix)
    {
        var ns = type.Namespace;
        return !string.IsNullOrEmpty(ns) &&
               (ns.Equals(namespacePrefix, StringComparison.Ordinal) ||
                ns.StartsWith(namespacePrefix + ".", StringComparison.Ordinal));
    }

    private static bool InspectType(Type? type, Assembly targetAssembly, string namespacePrefix, HashSet<Type> visited)
    {
        if (type is null)
        {
            return false;
        }

        if (type.HasElementType)
        {
            return InspectType(type.GetElementType(), targetAssembly, namespacePrefix, visited);
        }

        if (type.IsGenericParameter)
        {
            foreach (var constraint in type.GetGenericParameterConstraints())
            {
                if (InspectType(constraint, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }

            return false;
        }

        if (MatchesNamespacePrefix(type, namespacePrefix))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            foreach (var arg in type.GetGenericArguments())
            {
                if (InspectType(arg, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }
        }

        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        if (MatchesNamespacePrefix(definition, namespacePrefix))
        {
            return true;
        }

        if (definition.Assembly != targetAssembly || !visited.Add(definition))
        {
            return false;
        }

        if (InspectType(definition.BaseType, targetAssembly, namespacePrefix, visited))
        {
            return true;
        }

        foreach (var iface in definition.GetInterfaces())
        {
            if (InspectType(iface, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var attr in definition.CustomAttributes)
        {
            if (InspectType(attr.AttributeType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        const BindingFlags DeclaredAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var field in definition.GetFields(DeclaredAll))
        {
            if (InspectType(field.FieldType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var prop in definition.GetProperties(DeclaredAll))
        {
            if (InspectType(prop.PropertyType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var evt in definition.GetEvents(DeclaredAll))
        {
            if (InspectType(evt.EventHandlerType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        foreach (var ctor in definition.GetConstructors(DeclaredAll))
        {
            foreach (var param in ctor.GetParameters())
            {
                if (InspectType(param.ParameterType, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }

            var body = ctor.GetMethodBody();
            if (body is not null)
            {
                foreach (var local in body.LocalVariables)
                {
                    if (InspectType(local.LocalType, targetAssembly, namespacePrefix, visited))
                    {
                        return true;
                    }
                }
            }
        }

        foreach (var method in definition.GetMethods(DeclaredAll))
        {
            if (InspectType(method.ReturnType, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }

            if (method.IsGenericMethodDefinition)
            {
                foreach (var gArg in method.GetGenericArguments())
                {
                    if (InspectType(gArg, targetAssembly, namespacePrefix, visited))
                    {
                        return true;
                    }
                }
            }

            foreach (var param in method.GetParameters())
            {
                if (InspectType(param.ParameterType, targetAssembly, namespacePrefix, visited))
                {
                    return true;
                }
            }

            var body = method.GetMethodBody();
            if (body is not null)
            {
                foreach (var local in body.LocalVariables)
                {
                    if (InspectType(local.LocalType, targetAssembly, namespacePrefix, visited))
                    {
                        return true;
                    }
                }
            }
        }

        foreach (var nested in definition.GetNestedTypes(DeclaredAll))
        {
            if (InspectType(nested, targetAssembly, namespacePrefix, visited))
            {
                return true;
            }
        }

        return false;
    }
}

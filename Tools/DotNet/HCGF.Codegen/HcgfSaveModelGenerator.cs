using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace HCGF.Codegen
{
    /// <summary>
    /// Compile-time zero-allocation SaveBinaryIO codec generator for [HcgfSave] and [HcgfSaveStruct].
    /// Eliminates hand-written binary offsets while preserving ADR-001 zero-reflection IL2CPP safety.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class HcgfSaveModelGenerator : IIncrementalGenerator
    {
        private const string SaveAttr = "HCGF.Contracts.Save.HcgfSaveAttribute";
        private const string SaveStructAttr = "HCGF.Contracts.Save.HcgfSaveStructAttribute";
        private const string SaveFieldAttr = "HCGF.Contracts.Save.SaveFieldAttribute";
        private const int MaxCollectionCount = 65536;
        private const string NestedMarker = "0x3154534E46474348UL"; // HCGFNST1 in little-endian order

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var candidates = context.SyntaxProvider
                .CreateSyntaxProvider(
                    predicate: static (node, _) =>
                        (node is ClassDeclarationSyntax cds && cds.AttributeLists.Count > 0) ||
                        (node is StructDeclarationSyntax sds && sds.AttributeLists.Count > 0),
                    transform: static (ctx, _) => ExtractModel(ctx))
                .Where(static m => m != null)
                .Collect();

            context.RegisterSourceOutput(candidates, static (spc, models) =>
            {
                if (models.IsDefaultOrEmpty)
                    return;

                // Deduplicate partial declarations of the same type
                var seenTypes = new HashSet<string>(StringComparer.Ordinal);
                var unique = new List<SaveTypeModel>(models.Length);
                foreach (var m in models)
                {
                    if (seenTypes.Add(m.UniqueHintName))
                        unique.Add(m);
                }

                // HCGF017: Duplicate SaveKey within assembly
                var byKey = unique
                    .Where(m => !m.IsNestedStruct && !string.IsNullOrWhiteSpace(m.SaveKey))
                    .GroupBy(m => m.SaveKey, StringComparer.Ordinal);
                var duplicateKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var g in byKey)
                {
                    if (g.Count() > 1)
                    {
                        duplicateKeys.Add(g.Key);
                        var names = string.Join(", ", g.Select(x => x.FullTypeName));
                        foreach (var dup in g)
                        {
                            spc.ReportDiagnostic(Diagnostic.Create(
                                DiagnosticDescriptors.DuplicateSaveKey,
                                dup.Location,
                                g.Key,
                                names));
                        }
                    }
                }

                foreach (var m in unique)
                {
                    foreach (var d in m.Diagnostics)
                        spc.ReportDiagnostic(d);

                    if (m.HasFatalError || (!m.IsNestedStruct && duplicateKeys.Contains(m.SaveKey)))
                        continue;

                    var src = EmitSaveSource(m);
                    spc.AddSource(m.UniqueHintName + ".HcgfSave.g.cs", src);
                }
            });
        }

        private static SaveTypeModel ExtractModel(GeneratorSyntaxContext ctx)
        {
            var typeDecl = (TypeDeclarationSyntax)ctx.Node;
            var symbol = ctx.SemanticModel.GetDeclaredSymbol(typeDecl) as INamedTypeSymbol;
            if (symbol == null || symbol.IsAbstract)
                return null;

            AttributeData saveAttr = null;
            AttributeData structAttr = null;
            foreach (var attr in symbol.GetAttributes())
            {
                var name = attr.AttributeClass?.ToDisplayString();
                if (name == SaveAttr) saveAttr = attr;
                else if (name == SaveStructAttr) structAttr = attr;
            }

            if (saveAttr == null && structAttr == null)
                return null;

            var isNestedStruct = saveAttr == null;
            var diags = new List<Diagnostic>();
            var hasFatal = false;

            if (!IsTypeAndAncestorsPartial(symbol))
            {
                diags.Add(Diagnostic.Create(
                    DiagnosticDescriptors.SaveTypeMustBePartial,
                    typeDecl.Identifier.GetLocation(),
                    symbol.ToDisplayString()));
                hasFatal = true;
            }

            var saveKey = string.Empty;
            var version = 1;
            var bucket = 1; // HotProgress
            if (!isNestedStruct)
            {
                if (saveAttr.ConstructorArguments.Length >= 1 && saveAttr.ConstructorArguments[0].Value is string k)
                    saveKey = k;
                foreach (var na in saveAttr.NamedArguments)
                {
                    if (na.Key == "Version" && na.Value.Value != null)
                        version = Convert.ToInt32(na.Value.Value);
                    else if (na.Key == "Bucket" && na.Value.Value != null)
                        bucket = Convert.ToInt32(na.Value.Value);
                }

                if (string.IsNullOrWhiteSpace(saveKey))
                {
                    diags.Add(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidSaveFieldDefinition,
                        typeDecl.Identifier.GetLocation(),
                        symbol.Name,
                        symbol.ToDisplayString(),
                        "SaveKey cannot be empty."));
                    hasFatal = true;
                }
                if (version <= 0)
                {
                    diags.Add(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidSaveFieldDefinition,
                        typeDecl.Identifier.GetLocation(),
                        symbol.Name,
                        symbol.ToDisplayString(),
                        "SchemaVersion must be >= 1."));
                    hasFatal = true;
                }
            }

            var fields = new List<SaveFieldModel>();
            var usedOrders = new HashSet<int>();
            foreach (var member in symbol.GetMembers())
            {
                if (member.IsStatic || member.IsImplicitlyDeclared)
                    continue;

                AttributeData fieldAttr = null;
                foreach (var a in member.GetAttributes())
                {
                    if (a.AttributeClass?.ToDisplayString() == SaveFieldAttr)
                    {
                        fieldAttr = a;
                        break;
                    }
                }
                if (fieldAttr == null)
                    continue;

                ITypeSymbol memberType = null;
                var canSet = false;
                if (member is IPropertySymbol prop)
                {
                    memberType = prop.Type;
                    canSet = prop.SetMethod != null && !prop.IsReadOnly;
                }
                else if (member is IFieldSymbol fld)
                {
                    memberType = fld.Type;
                    canSet = !fld.IsReadOnly && !fld.IsConst;
                }
                else
                {
                    continue;
                }

                var loc = member.Locations.FirstOrDefault() ?? Location.None;
                var order = fieldAttr.ConstructorArguments.Length >= 1 && fieldAttr.ConstructorArguments[0].Value != null
                    ? Convert.ToInt32(fieldAttr.ConstructorArguments[0].Value)
                    : -1;
                if (order < 0)
                {
                    diags.Add(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidSaveFieldDefinition,
                        loc,
                        member.Name,
                        symbol.ToDisplayString(),
                        $"Order '{order}' must be >= 0."));
                    hasFatal = true;
                    continue;
                }
                if (!usedOrders.Add(order))
                {
                    diags.Add(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidSaveFieldDefinition,
                        loc,
                        member.Name,
                        symbol.ToDisplayString(),
                        $"Duplicate [SaveField({order})]."));
                    hasFatal = true;
                    continue;
                }

                var codec = ClassifyType(memberType, allowCollection: true);
                if (codec == null)
                {
                    diags.Add(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidSaveFieldDefinition,
                        loc,
                        member.Name,
                        symbol.ToDisplayString(),
                        $"Unsupported type '{memberType.ToDisplayString()}'. Supported: primitives, string, enum, T[], List<T>, HashSet<T>, Dictionary<K, V>, or [HcgfSaveStruct]."));
                    hasFatal = true;
                    continue;
                }

                var isMutableCollection = codec.Kind == FieldCodecKind.List ||
                    codec.Kind == FieldCodecKind.HashSet ||
                    codec.Kind == FieldCodecKind.Dictionary;
                if (!canSet && !isMutableCollection)
                {
                    diags.Add(Diagnostic.Create(
                        DiagnosticDescriptors.InvalidSaveFieldDefinition,
                        loc,
                        member.Name,
                        symbol.ToDisplayString(),
                        "Member must be writable (only List<T>, HashSet<T>, and Dictionary<K, V> may be getter-only)."));
                    hasFatal = true;
                    continue;
                }

                fields.Add(new SaveFieldModel(order, member.Name, canSet, codec));
            }

            fields.Sort((a, b) => a.Order.CompareTo(b.Order));

            var hasKeyMember = symbol.GetMembers("Key").Length > 0;
            var hasDefaultCtor = symbol.IsValueType || symbol.InstanceConstructors.Any(c => c.Parameters.Length == 0);
            var ns = symbol.ContainingNamespace == null || symbol.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : symbol.ContainingNamespace.ToDisplayString();

            var containers = new List<ContainerHeader>();
            var parent = symbol.ContainingType;
            while (parent != null)
            {
                containers.Add(new ContainerHeader(
                    GetAccessibilityKeyword(parent.DeclaredAccessibility),
                    parent.IsValueType ? "struct" : "class",
                    parent.Name));
                parent = parent.ContainingType;
            }
            containers.Reverse();

            return new SaveTypeModel(
                uniqueHintName: SanitizeHint(symbol.ToDisplayString()),
                fullTypeName: symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                ns: ns,
                containers: containers,
                accessibility: GetAccessibilityKeyword(symbol.DeclaredAccessibility),
                isValueType: symbol.IsValueType,
                isNestedStruct: isNestedStruct,
                typeName: symbol.Name,
                saveKey: saveKey,
                version: version,
                bucket: bucket,
                hasKeyMember: hasKeyMember,
                hasDefaultCtor: hasDefaultCtor,
                fields: fields,
                diagnostics: diags,
                hasFatalError: hasFatal,
                location: typeDecl.Identifier.GetLocation());
        }

        private static bool IsTypeAndAncestorsPartial(INamedTypeSymbol symbol)
        {
            for (var cur = symbol; cur != null; cur = cur.ContainingType)
            {
                var anyPartial = false;
                foreach (var sr in cur.DeclaringSyntaxReferences)
                {
                    if (sr.GetSyntax() is TypeDeclarationSyntax tds &&
                        tds.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword)))
                    {
                        anyPartial = true;
                        break;
                    }
                }
                if (!anyPartial)
                    return false;
            }
            return true;
        }

        private static FieldCodec ClassifyType(ITypeSymbol type, bool allowCollection)
        {
            if (type == null) return null;

            switch (type.SpecialType)
            {
                case SpecialType.System_Boolean: return FieldCodec.Primitive("Bool", "bool");
                case SpecialType.System_Byte: return FieldCodec.Primitive("Byte", "byte");
                case SpecialType.System_Int16: return FieldCodec.Primitive("Int16", "short");
                case SpecialType.System_UInt16: return FieldCodec.Primitive("UInt16", "ushort");
                case SpecialType.System_Int32: return FieldCodec.Primitive("Int32", "int");
                case SpecialType.System_UInt32: return FieldCodec.Primitive("UInt32", "uint");
                case SpecialType.System_Int64: return FieldCodec.Primitive("Int64", "long");
                case SpecialType.System_UInt64: return FieldCodec.Primitive("UInt64", "ulong");
                case SpecialType.System_Single: return FieldCodec.Primitive("Single", "float");
                case SpecialType.System_Double: return FieldCodec.Primitive("Double", "double");
                case SpecialType.System_String: return FieldCodec.String();
            }

            if (type.TypeKind == TypeKind.Enum && type is INamedTypeSymbol enumSym && enumSym.EnumUnderlyingType != null)
            {
                var underlying = ClassifyType(enumSym.EnumUnderlyingType, allowCollection: false);
                if (underlying != null && underlying.Kind == FieldCodecKind.Primitive)
                {
                    return FieldCodec.Enum(
                        enumSym.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        underlying.IoSuffix,
                        underlying.CSharpType);
                }
                return null;
            }

            if (allowCollection && type is IArrayTypeSymbol arrSym && arrSym.Rank == 1)
            {
                var elem = ClassifyType(arrSym.ElementType, allowCollection: false);
                if (elem != null)
                    return FieldCodec.Array(arrSym.ElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), elem);
                return null;
            }

            if (allowCollection && type is INamedTypeSymbol named && named.IsGenericType)
            {
                var genericName = named.ConstructedFrom.ToDisplayString();
                if (genericName == "System.Collections.Generic.List<T>" && named.TypeArguments.Length == 1)
                {
                    var elem = ClassifyType(named.TypeArguments[0], allowCollection: false);
                    if (elem != null)
                        return FieldCodec.List(named.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), elem);
                    return null;
                }
                if (genericName == "System.Collections.Generic.HashSet<T>" && named.TypeArguments.Length == 1)
                {
                    var elem = ClassifyType(named.TypeArguments[0], allowCollection: false);
                    if (elem != null)
                        return FieldCodec.HashSet(named.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), elem);
                    return null;
                }
                if (genericName == "System.Collections.Generic.Dictionary<TKey, TValue>" && named.TypeArguments.Length == 2)
                {
                    var keyCodec = ClassifyType(named.TypeArguments[0], allowCollection: false);
                    var valCodec = ClassifyType(named.TypeArguments[1], allowCollection: false);
                    var validKey = keyCodec != null &&
                        (keyCodec.Kind == FieldCodecKind.Primitive || keyCodec.Kind == FieldCodecKind.String || keyCodec.Kind == FieldCodecKind.Enum);
                    if (validKey && valCodec != null)
                    {
                        return FieldCodec.Dictionary(
                            named.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                            keyCodec,
                            named.TypeArguments[1].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                            valCodec);
                    }
                    return null;
                }
            }

            if (type is INamedTypeSymbol nested &&
                nested.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == SaveStructAttr))
            {
                return FieldCodec.Nested(
                    nested.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    nested.IsValueType);
            }

            return null;
        }

        private static string EmitSaveSource(SaveTypeModel m)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("// <auto-generated by HCGF.Codegen (HcgfSaveModelGenerator) />");
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Buffers;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using HCGF.Contracts.Modules;");
            sb.AppendLine("using HCGF.Contracts.Save;");
            sb.AppendLine();

            var indent = string.Empty;
            if (!string.IsNullOrEmpty(m.Namespace))
            {
                sb.AppendLine($"namespace {m.Namespace}");
                sb.AppendLine("{");
                indent += "    ";
            }

            foreach (var c in m.Containers)
            {
                sb.AppendLine($"{indent}{c.Accessibility} partial {c.Kind} {c.Name}");
                sb.AppendLine($"{indent}{{");
                indent += "    ";
            }

            if (!m.IsNestedStruct)
            {
                sb.AppendLine($"{indent}[HCGF.Contracts.Modules.Preserve]");
                sb.AppendLine($"{indent}{m.Accessibility} partial class {m.TypeName} : ISelfMigratingSaveModel");
                sb.AppendLine($"{indent}{{");
                var body = indent + "    ";

                if (!m.HasKeyMember)
                    sb.AppendLine($"{body}public const string Key = \"{Escape(m.SaveKey)}\";");
                sb.AppendLine($"{body}public string SaveKey => \"{Escape(m.SaveKey)}\";");
                sb.AppendLine($"{body}public int SchemaVersion => {m.Version};");
                sb.AppendLine($"{body}public SaveBucket Bucket => (SaveBucket){m.Bucket};");
                sb.AppendLine();
                sb.AppendLine($"{body}partial void OnResetToDefault();");
                sb.AppendLine($"{body}partial void OnMigrate(int fromVersion, ref SaveReader reader, ref bool handled);");
                sb.AppendLine($"{body}partial void OnAfterDeserialize(int schemaVersion);");
                sb.AppendLine();

                EmitResetMethod(sb, body, m.Fields, callHook: true);
                sb.AppendLine();
                EmitSerializeMethod(sb, body, m.Fields);
                sb.AppendLine();
                EmitDeserializeMethod(sb, body, m.Fields);

                sb.AppendLine($"{indent}}}");
            }
            else
            {
                var kind = m.IsValueType ? "struct" : "class";
                sb.AppendLine($"{indent}{m.Accessibility} partial {kind} {m.TypeName}");
                sb.AppendLine($"{indent}{{");
                var body = indent + "    ";

                EmitNestedWriteMethod(sb, body, m.Fields);
                sb.AppendLine();
                EmitNestedReadMethod(sb, body, m);

                sb.AppendLine($"{indent}}}");
            }

            for (var i = m.Containers.Count - 1; i >= 0; i--)
            {
                indent = indent.Substring(0, indent.Length - 4);
                sb.AppendLine($"{indent}}}");
            }
            if (!string.IsNullOrEmpty(m.Namespace))
                sb.AppendLine("}");

            return sb.ToString();
        }

        private static void EmitResetMethod(StringBuilder sb, string body, List<SaveFieldModel> fields, bool callHook)
        {
            sb.AppendLine($"{body}public void ResetToDefault()");
            sb.AppendLine($"{body}{{");
            var inner = body + "    ";
            foreach (var f in fields)
            {
                switch (f.Codec.Kind)
                {
                    case FieldCodecKind.String:
                        sb.AppendLine($"{inner}this.{f.Name} = string.Empty;");
                        break;
                    case FieldCodecKind.Array:
                        sb.AppendLine($"{inner}this.{f.Name} = Array.Empty<{f.Codec.ElementTypeName}>();");
                        break;
                    case FieldCodecKind.List:
                        if (f.CanSet)
                            sb.AppendLine($"{inner}if (this.{f.Name} != null) this.{f.Name}.Clear(); else this.{f.Name} = new List<{f.Codec.ElementTypeName}>();");
                        else
                            sb.AppendLine($"{inner}this.{f.Name}?.Clear();");
                        break;
                    case FieldCodecKind.HashSet:
                        if (f.CanSet)
                        {
                            var setCtorArgs = f.Codec.Element.Kind == FieldCodecKind.String ? "StringComparer.Ordinal" : string.Empty;
                            sb.AppendLine($"{inner}if (this.{f.Name} != null) this.{f.Name}.Clear(); else this.{f.Name} = new HashSet<{f.Codec.ElementTypeName}>({setCtorArgs});");
                        }
                        else
                        {
                            sb.AppendLine($"{inner}this.{f.Name}?.Clear();");
                        }
                        break;
                    case FieldCodecKind.Dictionary:
                        if (f.CanSet)
                        {
                            var dictCtorArgs = f.Codec.Key.Kind == FieldCodecKind.String ? "StringComparer.Ordinal" : string.Empty;
                            sb.AppendLine($"{inner}if (this.{f.Name} != null) this.{f.Name}.Clear(); else this.{f.Name} = new Dictionary<{f.Codec.KeyTypeName}, {f.Codec.ElementTypeName}>({dictCtorArgs});");
                        }
                        else
                        {
                            sb.AppendLine($"{inner}this.{f.Name}?.Clear();");
                        }
                        break;
                    case FieldCodecKind.Nested when !f.Codec.IsValueType:
                        sb.AppendLine($"{inner}this.{f.Name} = null;");
                        break;
                    default:
                        sb.AppendLine($"{inner}this.{f.Name} = default;");
                        break;
                }
            }
            if (callHook)
                sb.AppendLine($"{inner}OnResetToDefault();");
            sb.AppendLine($"{body}}}");
        }

        private static void EmitSerializeMethod(StringBuilder sb, string body, List<SaveFieldModel> fields)
        {
            sb.AppendLine($"{body}public void Serialize(IBufferWriter<byte> writer)");
            sb.AppendLine($"{body}{{");
            var inner = body + "    ";
            // Only nested values need backpatching. Adapt other IBufferWriters once per model.
            if (fields.Any(f => f.Codec.Kind == FieldCodecKind.Nested || f.Codec.Element?.Kind == FieldCodecKind.Nested))
            {
                sb.AppendLine($"{inner}if (writer is SaveByteBufferWriter buffer) {{ __HcgfSerialize(buffer); return; }}");
                sb.AppendLine($"{inner}var scratch = new SaveByteBufferWriter();");
                sb.AppendLine($"{inner}__HcgfSerialize(scratch);");
                sb.AppendLine($"{inner}scratch.WrittenSpan.CopyTo(writer.GetSpan(scratch.WrittenSpan.Length));");
                sb.AppendLine($"{inner}writer.Advance(scratch.WrittenSpan.Length);");
                sb.AppendLine($"{body}}}");
                sb.AppendLine($"{body}private void __HcgfSerialize(SaveByteBufferWriter writer)");
                sb.AppendLine($"{body}{{");
            }
            for (var i = 0; i < fields.Count; i++)
                EmitWriteField(sb, inner, "this." + fields[i].Name, fields[i].Codec, i);
            sb.AppendLine($"{body}}}");
        }

        private static void EmitDeserializeMethod(StringBuilder sb, string body, List<SaveFieldModel> fields)
        {
            var inner = body + "    ";
            sb.AppendLine($"{body}bool ISelfMigratingSaveModel.TryMigrateFrom(ReadOnlySpan<byte> payload, int fromVersion)");
            sb.AppendLine($"{body}{{");
            sb.AppendLine($"{inner}if (fromVersion < 1 || fromVersion >= SchemaVersion) return false;");
            sb.AppendLine($"{inner}ResetToDefault();");
            sb.AppendLine($"{inner}var reader = new SaveReader(payload);");
            sb.AppendLine($"{inner}var handled = false;");
            sb.AppendLine($"{inner}OnMigrate(fromVersion, ref reader, ref handled);");
            sb.AppendLine($"{inner}if (handled) OnAfterDeserialize(fromVersion);");
            sb.AppendLine($"{inner}return handled;");
            sb.AppendLine($"{body}}}");
            sb.AppendLine();
            sb.AppendLine($"{body}public void Deserialize(ReadOnlySpan<byte> payload, int schemaVersion)");
            sb.AppendLine($"{body}{{");
            sb.AppendLine($"{inner}if (schemaVersion != SchemaVersion)");
            sb.AppendLine($"{inner}{{");
            sb.AppendLine($"{inner}    if (((ISelfMigratingSaveModel)this).TryMigrateFrom(payload, schemaVersion)) return;");
            sb.AppendLine($"{inner}    throw new InvalidOperationException(\"Unsupported save schema version.\");");
            sb.AppendLine($"{inner}}}");
            sb.AppendLine($"{inner}ResetToDefault();");
            sb.AppendLine($"{inner}if (payload.Length == 0) {{ OnAfterDeserialize(schemaVersion); return; }}");
            sb.AppendLine($"{inner}var off = 0;");
            for (var i = 0; i < fields.Count; i++)
            {
                var f = fields[i];
                sb.AppendLine($"{inner}if (off < payload.Length)");
                sb.AppendLine($"{inner}{{");
                EmitReadField(sb, inner + "    ", "this." + f.Name, f.CanSet, f.Codec, i, throwOnFail: true);
                sb.AppendLine($"{inner}}}");
            }
            sb.AppendLine($"{inner}OnAfterDeserialize(schemaVersion);");
            sb.AppendLine($"{body}}}");
        }

        private static void EmitNestedWriteMethod(StringBuilder sb, string body, List<SaveFieldModel> fields)
        {
            sb.AppendLine($"{body}internal void __HcgfWriteTo(SaveByteBufferWriter writer)");
            sb.AppendLine($"{body}{{");
            var inner = body + "    ";
            sb.AppendLine($"{inner}SaveBinaryIO.WriteUInt64(writer, {NestedMarker});");
            sb.AppendLine($"{inner}var lengthOffset = writer.WrittenSpan.Length;");
            sb.AppendLine($"{inner}SaveBinaryIO.WriteInt32(writer, 0);");
            for (var i = 0; i < fields.Count; i++)
                EmitWriteField(sb, inner, "this." + fields[i].Name, fields[i].Codec, i);
            sb.AppendLine($"{inner}writer.PatchInt32(lengthOffset, writer.WrittenSpan.Length - lengthOffset - sizeof(int));");
            sb.AppendLine($"{body}}}");
        }

        private static void EmitNestedReadMethod(StringBuilder sb, string body, SaveTypeModel m)
        {
            sb.AppendLine($"{body}internal static bool __HcgfTryReadFrom(ReadOnlySpan<byte> source, ref int position, out {m.TypeName} result)");
            sb.AppendLine($"{body}{{");
            var inner = body + "    ";
            sb.AppendLine($"{inner}result = default;");
            sb.AppendLine($"{inner}if (!SaveBinaryIO.TryReadUInt64(source, ref position, out var marker) || marker != {NestedMarker} ||");
            sb.AppendLine($"{inner}    !SaveBinaryIO.TryReadInt32(source, ref position, out var length) || length < 0 || length > source.Length - position) return false;");
            sb.AppendLine($"{inner}var payload = source.Slice(position, length);");
            sb.AppendLine($"{inner}position += length;");
            sb.AppendLine($"{inner}var off = 0;");
            if (!m.IsValueType)
                sb.AppendLine($"{inner}result = new {m.TypeName}();");
            for (var i = 0; i < m.Fields.Count; i++)
            {
                var f = m.Fields[i];
                sb.AppendLine($"{inner}if (off == payload.Length) return true;");
                sb.AppendLine($"{inner}{{");
                EmitReadField(sb, inner + "    ", "result." + f.Name, f.CanSet, f.Codec, i, throwOnFail: false);
                sb.AppendLine($"{inner}}}");
            }
            sb.AppendLine($"{inner}return off == payload.Length;");
            sb.AppendLine($"{body}}}");
        }

        private static void EmitCollectionCount(StringBuilder sb, string ind, string count)
        {
            sb.AppendLine($"{ind}    if ({count} > {MaxCollectionCount}) throw new ArgumentOutOfRangeException(\"count\", \"Save collection exceeds {MaxCollectionCount} elements.\");");
            sb.AppendLine($"{ind}    SaveBinaryIO.WriteInt32(writer, {count});");
        }

        private static void EmitWriteField(StringBuilder sb, string ind, string expr, FieldCodec codec, int idx)
        {
            switch (codec.Kind)
            {
                case FieldCodecKind.Primitive:
                    sb.AppendLine($"{ind}SaveBinaryIO.Write{codec.IoSuffix}(writer, {expr});");
                    break;
                case FieldCodecKind.String:
                    sb.AppendLine($"{ind}SaveBinaryIO.WriteString(writer, {expr} ?? string.Empty);");
                    break;
                case FieldCodecKind.Enum:
                    sb.AppendLine($"{ind}SaveBinaryIO.Write{codec.IoSuffix}(writer, ({codec.CSharpType}){expr});");
                    break;
                case FieldCodecKind.Nested:
                    if (codec.IsValueType)
                    {
                        sb.AppendLine($"{ind}{expr}.__HcgfWriteTo(writer);");
                    }
                    else
                    {
                        sb.AppendLine($"{ind}var __n{idx} = {expr};");
                        sb.AppendLine($"{ind}SaveBinaryIO.WriteBool(writer, __n{idx} != null);");
                        sb.AppendLine($"{ind}if (__n{idx} != null) __n{idx}.__HcgfWriteTo(writer);");
                    }
                    break;
                case FieldCodecKind.Array:
                    sb.AppendLine($"{ind}var __a{idx} = {expr};");
                    sb.AppendLine($"{ind}if (__a{idx} == null) SaveBinaryIO.WriteInt32(writer, -1);");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    EmitCollectionCount(sb, ind, $"__a{idx}.Length");
                    sb.AppendLine($"{ind}    for (var __i{idx} = 0; __i{idx} < __a{idx}.Length; __i{idx}++)");
                    sb.AppendLine($"{ind}    {{");
                    EmitWriteField(sb, ind + "        ", $"__a{idx}[__i{idx}]", codec.Element, idx * 100 + 1);
                    sb.AppendLine($"{ind}    }}");
                    sb.AppendLine($"{ind}}}");
                    break;
                case FieldCodecKind.List:
                    sb.AppendLine($"{ind}var __l{idx} = {expr};");
                    sb.AppendLine($"{ind}if (__l{idx} == null) SaveBinaryIO.WriteInt32(writer, -1);");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    EmitCollectionCount(sb, ind, $"__l{idx}.Count");
                    sb.AppendLine($"{ind}    for (var __i{idx} = 0; __i{idx} < __l{idx}.Count; __i{idx}++)");
                    sb.AppendLine($"{ind}    {{");
                    EmitWriteField(sb, ind + "        ", $"__l{idx}[__i{idx}]", codec.Element, idx * 100 + 1);
                    sb.AppendLine($"{ind}    }}");
                    sb.AppendLine($"{ind}}}");
                    break;
                case FieldCodecKind.HashSet:
                    sb.AppendLine($"{ind}var __hs{idx} = {expr};");
                    sb.AppendLine($"{ind}if (__hs{idx} == null) SaveBinaryIO.WriteInt32(writer, -1);");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    EmitCollectionCount(sb, ind, $"__hs{idx}.Count");
                    sb.AppendLine($"{ind}    foreach (var __el{idx} in __hs{idx})");
                    sb.AppendLine($"{ind}    {{");
                    EmitWriteField(sb, ind + "        ", $"__el{idx}", codec.Element, idx * 100 + 1);
                    sb.AppendLine($"{ind}    }}");
                    sb.AppendLine($"{ind}}}");
                    break;
                case FieldCodecKind.Dictionary:
                    sb.AppendLine($"{ind}var __d{idx} = {expr};");
                    sb.AppendLine($"{ind}if (__d{idx} == null) SaveBinaryIO.WriteInt32(writer, -1);");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    EmitCollectionCount(sb, ind, $"__d{idx}.Count");
                    sb.AppendLine($"{ind}    foreach (var __kv{idx} in __d{idx})");
                    sb.AppendLine($"{ind}    {{");
                    EmitWriteField(sb, ind + "        ", $"__kv{idx}.Key", codec.Key, idx * 100 + 1);
                    EmitWriteField(sb, ind + "        ", $"__kv{idx}.Value", codec.Element, idx * 100 + 2);
                    sb.AppendLine($"{ind}    }}");
                    sb.AppendLine($"{ind}}}");
                    break;
            }
        }

        private static void EmitReadField(StringBuilder sb, string ind, string targetExpr, bool canSet, FieldCodec codec, int idx, bool throwOnFail)
        {
            var failStmt = throwOnFail
                ? "throw new FormatException(\"Corrupted or truncated save payload.\");"
                : "return false;";

            switch (codec.Kind)
            {
                case FieldCodecKind.Primitive:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryRead{codec.IoSuffix}(payload, ref off, out var __v{idx})) {failStmt}");
                    sb.AppendLine($"{ind}{targetExpr} = __v{idx};");
                    break;
                case FieldCodecKind.String:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryReadString(payload, ref off, out var __v{idx})) {failStmt}");
                    sb.AppendLine($"{ind}{targetExpr} = __v{idx};");
                    break;
                case FieldCodecKind.Enum:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryRead{codec.IoSuffix}(payload, ref off, out var __v{idx})) {failStmt}");
                    sb.AppendLine($"{ind}{targetExpr} = ({codec.EnumTypeName})__v{idx};");
                    break;
                case FieldCodecKind.Nested:
                    if (codec.IsValueType)
                    {
                        sb.AppendLine($"{ind}if (!{codec.NestedTypeName}.__HcgfTryReadFrom(payload, ref off, out var __v{idx})) {failStmt}");
                        sb.AppendLine($"{ind}{targetExpr} = __v{idx};");
                    }
                    else
                    {
                        sb.AppendLine($"{ind}if (!SaveBinaryIO.TryReadBool(payload, ref off, out var __has{idx})) {failStmt}");
                        sb.AppendLine($"{ind}if (__has{idx})");
                        sb.AppendLine($"{ind}{{");
                        sb.AppendLine($"{ind}    if (!{codec.NestedTypeName}.__HcgfTryReadFrom(payload, ref off, out var __v{idx})) {failStmt}");
                        sb.AppendLine($"{ind}    {targetExpr} = __v{idx};");
                        sb.AppendLine($"{ind}}}");
                        sb.AppendLine($"{ind}else {{ {targetExpr} = null; }}");
                    }
                    break;
                case FieldCodecKind.Array:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var __len{idx}) || __len{idx} < -1 || __len{idx} > {MaxCollectionCount}) {failStmt}");
                    sb.AppendLine($"{ind}if (__len{idx} < 0) {{ {targetExpr} = null; }}");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    sb.AppendLine($"{ind}    var __arr{idx} = __len{idx} == 0 ? Array.Empty<{codec.ElementTypeName}>() : new {codec.ElementTypeName}[__len{idx}];");
                    sb.AppendLine($"{ind}    for (var __i{idx} = 0; __i{idx} < __len{idx}; __i{idx}++)");
                    sb.AppendLine($"{ind}    {{");
                    EmitReadField(sb, ind + "        ", $"__arr{idx}[__i{idx}]", true, codec.Element, idx * 100 + 1, throwOnFail);
                    sb.AppendLine($"{ind}    }}");
                    sb.AppendLine($"{ind}    {targetExpr} = __arr{idx};");
                    sb.AppendLine($"{ind}}}");
                    break;
                case FieldCodecKind.List:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var __len{idx}) || __len{idx} < -1 || __len{idx} > {MaxCollectionCount}) {failStmt}");
                    sb.AppendLine($"{ind}if (__len{idx} < 0)");
                    sb.AppendLine($"{ind}{{");
                    if (canSet)
                        sb.AppendLine($"{ind}    {targetExpr} = null;");
                    else
                        sb.AppendLine($"{ind}    {targetExpr}?.Clear();");
                    sb.AppendLine($"{ind}}}");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    if (canSet)
                        sb.AppendLine($"{ind}    var __list{idx} = {targetExpr} ?? new List<{codec.ElementTypeName}>(__len{idx});");
                    else
                        sb.AppendLine($"{ind}    var __list{idx} = {targetExpr};");
                    sb.AppendLine($"{ind}    if (__list{idx} != null)");
                    sb.AppendLine($"{ind}    {{");
                    sb.AppendLine($"{ind}        __list{idx}.Clear();");
                    sb.AppendLine($"{ind}        for (var __i{idx} = 0; __i{idx} < __len{idx}; __i{idx}++)");
                    sb.AppendLine($"{ind}        {{");
                    sb.AppendLine($"{ind}            {codec.ElementTypeName} __el{idx} = default;");
                    EmitReadField(sb, ind + "            ", $"__el{idx}", true, codec.Element, idx * 100 + 1, throwOnFail);
                    sb.AppendLine($"{ind}            __list{idx}.Add(__el{idx});");
                    sb.AppendLine($"{ind}        }}");
                    sb.AppendLine($"{ind}    }}");
                    if (canSet)
                        sb.AppendLine($"{ind}    {targetExpr} = __list{idx};");
                    sb.AppendLine($"{ind}}}");
                    break;
                case FieldCodecKind.HashSet:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var __len{idx}) || __len{idx} < -1 || __len{idx} > {MaxCollectionCount}) {failStmt}");
                    sb.AppendLine($"{ind}if (__len{idx} < 0)");
                    sb.AppendLine($"{ind}{{");
                    if (canSet)
                        sb.AppendLine($"{ind}    {targetExpr} = null;");
                    else
                        sb.AppendLine($"{ind}    {targetExpr}?.Clear();");
                    sb.AppendLine($"{ind}}}");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    if (canSet)
                    {
                        var setCtorArgs = codec.Element.Kind == FieldCodecKind.String ? "StringComparer.Ordinal" : string.Empty;
                        sb.AppendLine($"{ind}    var __set{idx} = {targetExpr} ?? new HashSet<{codec.ElementTypeName}>({setCtorArgs});");
                    }
                    else
                    {
                        sb.AppendLine($"{ind}    var __set{idx} = {targetExpr};");
                    }
                    sb.AppendLine($"{ind}    if (__set{idx} != null)");
                    sb.AppendLine($"{ind}    {{");
                    sb.AppendLine($"{ind}        __set{idx}.Clear();");
                    sb.AppendLine($"{ind}        for (var __i{idx} = 0; __i{idx} < __len{idx}; __i{idx}++)");
                    sb.AppendLine($"{ind}        {{");
                    sb.AppendLine($"{ind}            {codec.ElementTypeName} __el{idx} = default;");
                    EmitReadField(sb, ind + "            ", $"__el{idx}", true, codec.Element, idx * 100 + 1, throwOnFail);
                    sb.AppendLine($"{ind}            __set{idx}.Add(__el{idx});");
                    sb.AppendLine($"{ind}        }}");
                    sb.AppendLine($"{ind}    }}");
                    if (canSet)
                        sb.AppendLine($"{ind}    {targetExpr} = __set{idx};");
                    sb.AppendLine($"{ind}}}");
                    break;
                case FieldCodecKind.Dictionary:
                    sb.AppendLine($"{ind}if (!SaveBinaryIO.TryReadInt32(payload, ref off, out var __len{idx}) || __len{idx} < -1 || __len{idx} > {MaxCollectionCount}) {failStmt}");
                    sb.AppendLine($"{ind}if (__len{idx} < 0)");
                    sb.AppendLine($"{ind}{{");
                    if (canSet)
                        sb.AppendLine($"{ind}    {targetExpr} = null;");
                    else
                        sb.AppendLine($"{ind}    {targetExpr}?.Clear();");
                    sb.AppendLine($"{ind}}}");
                    sb.AppendLine($"{ind}else");
                    sb.AppendLine($"{ind}{{");
                    if (canSet)
                    {
                        var dictCtorArgs = codec.Key.Kind == FieldCodecKind.String ? $"__len{idx}, StringComparer.Ordinal" : $"__len{idx}";
                        sb.AppendLine($"{ind}    var __dict{idx} = {targetExpr} ?? new Dictionary<{codec.KeyTypeName}, {codec.ElementTypeName}>({dictCtorArgs});");
                    }
                    else
                    {
                        sb.AppendLine($"{ind}    var __dict{idx} = {targetExpr};");
                    }
                    sb.AppendLine($"{ind}    if (__dict{idx} != null)");
                    sb.AppendLine($"{ind}    {{");
                    sb.AppendLine($"{ind}        __dict{idx}.Clear();");
                    sb.AppendLine($"{ind}        for (var __i{idx} = 0; __i{idx} < __len{idx}; __i{idx}++)");
                    sb.AppendLine($"{ind}        {{");
                    sb.AppendLine($"{ind}            {codec.KeyTypeName} __k{idx} = default;");
                    EmitReadField(sb, ind + "            ", $"__k{idx}", true, codec.Key, idx * 100 + 1, throwOnFail);
                    sb.AppendLine($"{ind}            {codec.ElementTypeName} __val{idx} = default;");
                    EmitReadField(sb, ind + "            ", $"__val{idx}", true, codec.Element, idx * 100 + 2, throwOnFail);
                    sb.AppendLine($"{ind}            __dict{idx}[__k{idx}] = __val{idx};");
                    sb.AppendLine($"{ind}        }}");
                    sb.AppendLine($"{ind}    }}");
                    if (canSet)
                        sb.AppendLine($"{ind}    {targetExpr} = __dict{idx};");
                    sb.AppendLine($"{ind}}}");
                    break;
            }
        }

        private static string GetAccessibilityKeyword(Accessibility a)
        {
            switch (a)
            {
                case Accessibility.Public: return "public";
                case Accessibility.Internal: return "internal";
                case Accessibility.Protected: return "protected";
                case Accessibility.ProtectedOrInternal: return "protected internal";
                case Accessibility.Private: return "private";
                default: return "internal";
            }
        }

        private static string SanitizeHint(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (var c in name)
                sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            return sb.ToString();
        }

        private static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

        private enum FieldCodecKind { Primitive, String, Enum, Nested, Array, List, HashSet, Dictionary }

        private sealed class FieldCodec
        {
            public FieldCodecKind Kind { get; }
            public string IoSuffix { get; }
            public string CSharpType { get; }
            public string EnumTypeName { get; }
            public string NestedTypeName { get; }
            public bool IsValueType { get; }
            public string KeyTypeName { get; }
            public FieldCodec Key { get; }
            public string ElementTypeName { get; }
            public FieldCodec Element { get; }

            private FieldCodec(FieldCodecKind kind, string ioSuffix = null, string csType = null,
                string enumType = null, string nestedType = null, bool isValueType = false,
                string elemTypeName = null, FieldCodec elem = null,
                string keyTypeName = null, FieldCodec key = null)
            {
                Kind = kind;
                IoSuffix = ioSuffix;
                CSharpType = csType;
                EnumTypeName = enumType;
                NestedTypeName = nestedType;
                IsValueType = isValueType;
                KeyTypeName = keyTypeName;
                Key = key;
                ElementTypeName = elemTypeName;
                Element = elem;
            }

            public static FieldCodec Primitive(string ioSuffix, string csType) => new FieldCodec(FieldCodecKind.Primitive, ioSuffix, csType);
            public static FieldCodec String() => new FieldCodec(FieldCodecKind.String);
            public static FieldCodec Enum(string enumType, string ioSuffix, string csType) => new FieldCodec(FieldCodecKind.Enum, ioSuffix, csType, enumType);
            public static FieldCodec Nested(string nestedType, bool isValueType) => new FieldCodec(FieldCodecKind.Nested, nestedType: nestedType, isValueType: isValueType);
            public static FieldCodec Array(string elemTypeName, FieldCodec elem) => new FieldCodec(FieldCodecKind.Array, elemTypeName: elemTypeName, elem: elem);
            public static FieldCodec List(string elemTypeName, FieldCodec elem) => new FieldCodec(FieldCodecKind.List, elemTypeName: elemTypeName, elem: elem);
            public static FieldCodec HashSet(string elemTypeName, FieldCodec elem) => new FieldCodec(FieldCodecKind.HashSet, elemTypeName: elemTypeName, elem: elem);
            public static FieldCodec Dictionary(string keyTypeName, FieldCodec key, string valTypeName, FieldCodec val)
                => new FieldCodec(FieldCodecKind.Dictionary, elemTypeName: valTypeName, elem: val, keyTypeName: keyTypeName, key: key);
        }

        private sealed class SaveFieldModel
        {
            public int Order { get; }
            public string Name { get; }
            public bool CanSet { get; }
            public FieldCodec Codec { get; }

            public SaveFieldModel(int order, string name, bool canSet, FieldCodec codec)
            {
                Order = order;
                Name = name;
                CanSet = canSet;
                Codec = codec;
            }
        }

        private sealed class ContainerHeader
        {
            public string Accessibility { get; }
            public string Kind { get; }
            public string Name { get; }

            public ContainerHeader(string accessibility, string kind, string name)
            {
                Accessibility = accessibility;
                Kind = kind;
                Name = name;
            }
        }

        private sealed class SaveTypeModel
        {
            public string UniqueHintName { get; }
            public string FullTypeName { get; }
            public string Namespace { get; }
            public List<ContainerHeader> Containers { get; }
            public string Accessibility { get; }
            public bool IsValueType { get; }
            public bool IsNestedStruct { get; }
            public string TypeName { get; }
            public string SaveKey { get; }
            public int Version { get; }
            public int Bucket { get; }
            public bool HasKeyMember { get; }
            public bool HasDefaultCtor { get; }
            public List<SaveFieldModel> Fields { get; }
            public List<Diagnostic> Diagnostics { get; }
            public bool HasFatalError { get; }
            public Location Location { get; }

            public SaveTypeModel(
                string uniqueHintName, string fullTypeName, string ns, List<ContainerHeader> containers,
                string accessibility, bool isValueType, bool isNestedStruct, string typeName,
                string saveKey, int version, int bucket, bool hasKeyMember, bool hasDefaultCtor,
                List<SaveFieldModel> fields, List<Diagnostic> diagnostics, bool hasFatalError, Location location)
            {
                UniqueHintName = uniqueHintName;
                FullTypeName = fullTypeName;
                Namespace = ns;
                Containers = containers;
                Accessibility = accessibility;
                IsValueType = isValueType;
                IsNestedStruct = isNestedStruct;
                TypeName = typeName;
                SaveKey = saveKey;
                Version = version;
                Bucket = bucket;
                HasKeyMember = hasKeyMember;
                HasDefaultCtor = hasDefaultCtor;
                Fields = fields;
                Diagnostics = diagnostics;
                HasFatalError = hasFatalError;
                Location = location;
            }
        }
    }
}

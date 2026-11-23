using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

class Splitter
{
    static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static ClassDeclarationSyntax Target(SyntaxNode root, string name) => root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name);
    static IEnumerable<string> Parts(string file) => Directory.GetFiles(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + "*.cs").OrderBy(x => x, StringComparer.Ordinal);
    static object Snapshot(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        var members = new List<string>();
        var fields = new List<string>();
        foreach (var part in Parts(file))
        {
            var type = Target(CSharpSyntaxTree.ParseText(File.ReadAllText(part)).GetRoot(), name);
            foreach (var member in type.Members)
            {
                members.Add(Hash(member.ToFullString()));
                if (member is FieldDeclarationSyntax || member is PropertyDeclarationSyntax || member is EventFieldDeclarationSyntax)
                    fields.Add(Path.GetFileName(part) + ":" + Hash(member.ToFullString()));
            }
        }
        return new { members = members.OrderBy(x => x, StringComparer.Ordinal).ToArray(), fields = fields.ToArray(), meta = Hash(File.ReadAllText(file + ".meta")) };
    }
    static void Main(string[] args)
    {
        string rootPath = args[0], configPath = args[1], operation = args[2];
        var config = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string[]>>>(File.ReadAllText(configPath))!;
        if (operation == "snapshot" || operation == "verify")
        {
            var snapshots = config.ToDictionary(pair => pair.Key, pair => Snapshot(Path.Combine(rootPath, pair.Key)));
            string text = JsonSerializer.Serialize(snapshots, new JsonSerializerOptions { WriteIndented = true });
            string snapshotPath = Path.Combine(Path.GetDirectoryName(configPath)!, "baseline.json");
            if (operation == "snapshot") File.WriteAllText(snapshotPath, text);
            else if (File.ReadAllText(snapshotPath) != text) throw new InvalidOperationException("Member content/order or component GUID changed.");
            Console.WriteLine(operation == "snapshot" ? "Saved member, field-order and GUID baseline." : "PASS: all class members unchanged; field/property order and component GUIDs preserved.");
            return;
        }
        foreach (var (relative, groups) in config)
        {
            if (args.Length > 3 && Path.GetFileNameWithoutExtension(relative) != args[3]) continue;
            string file = Path.Combine(rootPath, relative), name = Path.GetFileNameWithoutExtension(file);
            string original = File.ReadAllText(file);
            var syntax = CSharpSyntaxTree.ParseText(original).GetCompilationUnitRoot();
            if (syntax.ContainsDiagnostics) throw new InvalidOperationException("Invalid input syntax: " + file);
            var type = Target(syntax, name);
            string ns = type.Ancestors().OfType<NamespaceDeclarationSyntax>().Single().Name.ToString();
            var methodGroups = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (group, methods) in groups)
                foreach (string method in methods)
                    if (!methodGroups.TryAdd(method, group)) throw new InvalidOperationException("Duplicate method assignment: " + method);
            var actualNames = type.Members.OfType<MethodDeclarationSyntax>().Select(m => m.Identifier.ValueText).ToHashSet();
            var missing = methodGroups.Keys.Except(actualNames).ToArray();
            if (missing.Length > 0) throw new InvalidOperationException("Missing method names in " + name + ": " + string.Join(", ", missing));
            var selected = type.Members.OfType<MethodDeclarationSyntax>().Where(m => methodGroups.ContainsKey(m.Identifier.ValueText)).ToHashSet<MemberDeclarationSyntax>();
            var kept = type.Members.Where(m => !selected.Contains(m));
            var modifiers = type.Modifiers;
            if (!modifiers.Any(SyntaxKind.PartialKeyword)) modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.PartialKeyword).WithTrailingTrivia(SyntaxFactory.Space));
            var updated = syntax.ReplaceNode(type, type.WithModifiers(modifiers).WithMembers(SyntaxFactory.List(kept)));
            var outputs = new Dictionary<string, string> { [file] = updated.ToFullString() };
            foreach (var (group, _) in groups)
            {
                string part = Path.Combine(Path.GetDirectoryName(file)!, name + "." + group + ".cs");
                if (File.Exists(part)) throw new InvalidOperationException("Output already exists: " + part);
                string members = string.Concat(type.Members.OfType<MethodDeclarationSyntax>().Where(m => methodGroups.GetValueOrDefault(m.Identifier.ValueText) == group).Select(m => m.ToFullString()));
                string usings = string.Concat(syntax.Usings.Select(u => u.ToFullString()));
                outputs.Add(part, usings + "\nnamespace " + ns + "\n{\n    public partial class " + name + "\n    {\n" + members + "    }\n}\n");
            }
            foreach (var (path, content) in outputs)
            {
                int lines = content.Count(c => c == '\n');
                if (lines > 800) throw new InvalidOperationException($"Too large: {Path.GetFileName(path)}: {lines}");
                if (CSharpSyntaxTree.ParseText(content).GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidOperationException("Invalid output syntax: " + path);
                Console.WriteLine($"{Path.GetFileName(path)}: {lines} lines");
            }
            if (operation == "apply")
            {
                string backup = Path.Combine(Path.GetDirectoryName(configPath)!, "before", relative);
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                File.WriteAllText(backup, original);
                foreach (var (path, content) in outputs) File.WriteAllText(path, content);
            }
        }
    }
}

using System;
using System.Globalization;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class CompareConstructors
{
    static string Body(MethodDefinition method)
    {
        var instructions = method.Body.Instructions;
        string Operand(object value) => value switch
        {
            null => "",
            Instruction target => "I" + instructions.IndexOf(target),
            Instruction[] targets => string.Join(",", targets.Select(t => "I" + instructions.IndexOf(t))),
            MethodReference reference => reference.FullName,
            FieldReference reference => reference.FullName,
            TypeReference reference => reference.FullName,
            VariableDefinition variable => "V" + variable.Index + ":" + variable.VariableType.FullName,
            ParameterDefinition parameter => "P" + parameter.Index + ":" + parameter.ParameterType.FullName,
            float number => BitConverter.SingleToInt32Bits(number).ToString("X8"),
            double number => BitConverter.DoubleToInt64Bits(number).ToString("X16"),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
        };
        return string.Join("\n", instructions.Select(i => i.OpCode.Name + " " + Operand(i.Operand)));
    }
    static void Main(string[] args)
    {
        using var before = ModuleDefinition.ReadModule(args[0]);
        using var after = ModuleDefinition.ReadModule(args[1]);
        foreach (string name in new[] { "TerrariaMod.UI.GameHUD", "TerrariaMod.Player.PlayerController2D", "TerrariaMod.Player.PlayerInteraction" })
        {
            var a = before.GetType(name);
            var b = after.GetType(name);
            var constructors = a.Methods.Where(m => m.IsConstructor).ToArray();
            if (constructors.Length != b.Methods.Count(m => m.IsConstructor)) throw new Exception("Constructor count changed: " + name);
            foreach (var method in constructors)
            {
                var other = b.Methods.Single(m => m.FullName == method.FullName);
                if (Body(method) != Body(other)) throw new Exception("Constructor IL changed: " + method.FullName);
            }
            Console.WriteLine($"PASS {name}: {constructors.Length} constructor/static-initializer bodies identical after resolving metadata tokens.");
        }
    }
}

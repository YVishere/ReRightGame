using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class AdminJsonGrammar
{
    internal const string RootRule = "root";
    private const int maxWhitespaceRun = 2;
    private const int tokenBudgetMargin = 8;
    private static readonly Regex fieldNamePattern = new Regex("^[a-z][a-z0-9_]*$");

    public string Gbnf { get; }
    public int MaxOutputChars { get; }
    public int TokenBudget => MaxOutputChars + tokenBudgetMargin;

    private AdminJsonGrammar(string gbnf, int maxOutputChars)
    {
        Gbnf = gbnf;
        MaxOutputChars = maxOutputChars;
    }

    internal static AdminJsonGrammar Object(params AdminJsonField[] fields)
    {
        if (fields == null || fields.Length == 0)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "An admin output grammar needs at least one field.");
        var seen = new HashSet<string>();
        foreach (AdminJsonField field in fields)
        {
            if (field == null)
                throw new LLMEngineException(LLMFailure.InvalidRequest, "An admin output grammar was given a null field.");
            if (!seen.Add(field.Name))
                throw new LLMEngineException(LLMFailure.InvalidRequest, $"An admin output grammar lists the field '{field.Name}' twice.");
        }

        var gbnf = new StringBuilder();
        gbnf.Append(RootRule).Append(" ::= \"{\" ws ");
        gbnf.Append(string.Join(" ws \",\" ws ", fields.Select((field, index) => $"\"\\\"{field.Name}\\\"\" ws \":\" ws {ValueRule(index)}")));
        gbnf.Append(" ws \"}\"\n");
        for (int i = 0; i < fields.Length; i++)
            gbnf.Append(ValueRule(i)).Append(" ::= \"\\\"\" text-char{1,").Append(fields[i].MaxChars).Append("} \"\\\"\"\n");
        gbnf.Append(@"text-char ::= [^""\\\x7F\x00-\x1F] | [\\] [""\\]").Append('\n');
        gbnf.Append("ws ::= [ \\n]{0,").Append(maxWhitespaceRun).Append("}\n");

        int whitespaceSlots = 2 + 4 * fields.Length;
        int punctuation = 2 + (fields.Length - 1) + fields.Length;
        int fieldChars = fields.Sum(field => field.Name.Length + 2 + 2 + field.MaxChars * 2);
        return new AdminJsonGrammar(gbnf.ToString(), punctuation + fieldChars + whitespaceSlots * maxWhitespaceRun);
    }

    internal static void RequireFieldName(string name)
    {
        if (name == null || !fieldNamePattern.IsMatch(name))
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin output field names use lowercase letters, digits and '_' and start with a letter, got '{name}'.");
    }

    private static string ValueRule(int fieldIndex) => $"field-{fieldIndex + 1}";
}

internal sealed class AdminJsonField
{
    public string Name { get; }
    public int MaxChars { get; }

    private AdminJsonField(string name, int maxChars)
    {
        Name = name;
        MaxChars = maxChars;
    }

    internal static AdminJsonField Text(string name, int maxChars)
    {
        AdminJsonGrammar.RequireFieldName(name);
        if (maxChars <= 0)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin output field '{name}' needs a positive character limit, got {maxChars}.");
        return new AdminJsonField(name, maxChars);
    }
}

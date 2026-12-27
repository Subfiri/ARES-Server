using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.Scripts;

namespace Ares.GameDataExtract.Tests;

public sealed class ScriptMemberChainTests
{
    private static ScriptLayouts MakeLayouts(
        Dictionary<string, ScriptTypeDefinition>? types = null,
        Dictionary<string, ScriptEnumDefinition>? enums = null) =>
        new(types ?? [], enums ?? []);

    private static ScriptMemberDefinition Member(string name) =>
        new(name, ScriptMemberType.Bool);

    [Fact]
    public void Of_returns_derived_first_chain_and_resolves_member_indices()
    {
        ScriptLayouts layouts = MakeLayouts(types: new Dictionary<string, ScriptTypeDefinition>
        {
            ["UBase"] = new("UBase", "UObject", [Member("BaseA"), Member("BaseB")]),
            ["UDerived"] = new("UDerived", "UBase", [Member("DerivedA")]),
        });

        ScriptMemberChain chain = ScriptMemberChain.Of(layouts, "UDerived", "DerivedA");

        Assert.Equal(3, chain.Count);
        Assert.Equal(0, chain.Index("DerivedA"));
        Assert.Equal(1, chain.Index("BaseA"));
        Assert.Equal(2, chain.Index("BaseB"));
        Assert.Throws<InvalidDataException>(() => chain.Index("Missing"));
    }

    [Fact]
    public void Index_rejects_duplicate_member_names_across_inheritance_chain()
    {
        ScriptLayouts layouts = MakeLayouts(types: new Dictionary<string, ScriptTypeDefinition>
        {
            ["UBase"] = new("UBase", "UObject", [Member("Shared")]),
            ["UDerived"] = new("UDerived", "UBase", [Member("Shared")]),
        });

        ScriptMemberChain chain = ScriptMemberChain.Of(layouts, "UDerived", "Shared");

        Assert.Throws<InvalidDataException>(() => chain.Index("Shared"));
    }

    [Fact]
    public void ExpectReflected_checks_exact_member_names_and_order()
    {
        ScriptLayouts layouts = MakeLayouts(types: new Dictionary<string, ScriptTypeDefinition>
        {
            ["FItem"] = new("FItem", null, [Member("First"), Member("Second")]),
        });

        ScriptMemberChain.ExpectReflected(layouts, "FItem", "First", "Second");
        Assert.Throws<InvalidDataException>(() => ScriptMemberChain.ExpectReflected(layouts, "FItem", "Second", "First"));
        Assert.Throws<InvalidDataException>(() => ScriptMemberChain.ExpectReflected(layouts, "FItem", "First"));
        Assert.Throws<InvalidDataException>(() => ScriptMemberChain.ExpectReflected(layouts, "FMissing", "First"));
    }

    [Fact]
    public void ExpectEnum_requires_sequential_values_and_exact_entry_names()
    {
        ScriptLayouts layouts = MakeLayouts(enums: new Dictionary<string, ScriptEnumDefinition>
        {
            ["EGood"] = new("EGood", ["Zero", "One", "Two"], [0, 1, 2]),
            ["EGap"] = new("EGap", ["Zero", "Two"], [0, 2]),
        });

        ScriptMemberChain.ExpectEnum(layouts, "EGood", "Zero", "One", "Two");
        Assert.Throws<InvalidDataException>(() => ScriptMemberChain.ExpectEnum(layouts, "EGood", "Zero", "Two", "One"));
        Assert.Throws<InvalidDataException>(() => ScriptMemberChain.ExpectEnum(layouts, "EGap", "Zero", "Two"));
        Assert.Throws<InvalidDataException>(() => ScriptMemberChain.ExpectEnum(layouts, "EMissing", "Zero"));
    }
}

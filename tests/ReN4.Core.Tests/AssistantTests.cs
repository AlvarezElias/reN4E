using System.Text.Json.Nodes;
using ReN4.Core.Actions;
using ReN4.Core.Assistant;
using ReN4.Core.Json;
using ReN4.Core.Validation;

namespace ReN4.Core.Tests;

public class ActionCatalogTests
{
    private static JsonObject SchemaDefs() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "schemas", "profile.v1.json")))!["$defs"]!.AsObject();

    [Fact]
    public void Catalog_has_exactly_the_action_types_of_the_code_and_the_schema()
    {
        var types = ActionCatalog.All.Select(a => a.Type).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(ActionTypes.Known.Keys.Order(StringComparer.Ordinal), types);
        Assert.Equal(types.Count, types.Distinct().Count());
        var inSchema = SchemaDefs().Where(d => d.Key.StartsWith("action-", StringComparison.Ordinal)).Select(d => d.Key["action-".Length..]);
        Assert.Equal(inSchema.Order(StringComparer.Ordinal), types);
    }

    [Fact]
    public void Every_catalog_parameter_exists_in_the_schema_with_the_same_shape()
    {
        var defs = SchemaDefs();
        foreach (var action in ActionCatalog.All)
        {
            var def = defs["action-" + action.Type]!;
            var properties = def["properties"]!.AsObject();
            var schemaNames = properties.Select(p => p.Key).Where(n => n != "type").Order(StringComparer.Ordinal).ToList();
            Assert.Equal(schemaNames, action.Parameters.Select(p => p.Name).Order(StringComparer.Ordinal).ToList());

            foreach (var parameter in action.Parameters)
            {
                var property = properties[parameter.Name]!;
                if (property["$ref"]?.GetValue<string>() is { } reference)
                {
                    Assert.StartsWith("#/$defs/", reference);
                    property = defs[reference["#/$defs/".Length..]]!;
                }

                var expectedType = parameter.Kind switch
                {
                    ParameterKind.Text or ParameterKind.Choice => "string",
                    ParameterKind.Integer => "integer",
                    ParameterKind.Boolean => "boolean",
                    ParameterKind.TextList or ParameterKind.ActionList => "array",
                    _ => "object",
                };
                if (parameter.Kind == ParameterKind.Choice)
                {
                    Assert.Equal(
                        property["enum"]!.AsArray().Select(n => n!.GetValue<string>()),
                        parameter.Values);
                }
                else
                {
                    Assert.Equal(expectedType, property["type"]!.GetValue<string>());
                }

                Assert.Equal(property["minimum"]?.GetValue<int>(), parameter.Min);
                Assert.Equal(property["maximum"]?.GetValue<int>(), parameter.Max);
            }
        }
    }

    [Fact]
    public void Required_parameters_match_the_schema()
    {
        var defs = SchemaDefs();
        foreach (var action in ActionCatalog.All)
        {
            var required = (defs["action-" + action.Type]!["required"]?.AsArray() ?? [])
                .Select(n => n!.GetValue<string>()).Where(n => n != "type").Order(StringComparer.Ordinal).ToList();
            Assert.Equal(required, action.Parameters.Where(p => p.Required).Select(p => p.Name).Order(StringComparer.Ordinal).ToList());
        }
    }

    private static ProfileAction ParseExample(ActionInfo info, out IReadOnlyList<ValidationIssue> issues)
    {
        var profile = TestSupport.Parse(
            $$"""{ "schemaVersion": 1, "id": "demo", "name": "Demo", "pages": [ { "id": "principal", "keys": { "1,1": { "onPress": {{info.Example}} } } } ] }""");
        issues = ProfileValidator.Validate(profile);
        return profile.Pages[0].Keys!["1,1"].OnPress!;
    }

    [Fact]
    public void Every_example_is_valid_and_of_its_own_type()
    {
        foreach (var info in ActionCatalog.All)
        {
            var action = ParseExample(info, out var issues);

            Assert.False(action is UnknownAction, info.Type);
            Assert.Equal(info.Type, action.Type);
            Assert.Empty(issues);
        }
    }

    [Fact]
    public void Declared_sensitivity_matches_what_the_code_decides_for_the_example()
    {
        foreach (var info in ActionCatalog.All)
        {
            var action = ParseExample(info, out _);
            switch (info.Sensitivity)
            {
                case Sensitivity.Yes:
                    Assert.True(action.IsSensitive, info.Type);
                    break;
                case Sensitivity.No:
                    Assert.False(action.IsSensitive, info.Type);
                    break;
                default:
                    Assert.False(string.IsNullOrWhiteSpace(info.SensitiveNote), info.Type);
                    break;
            }
        }
    }

    [Fact]
    public void Every_action_has_spanish_name_group_and_help()
    {
        foreach (var info in ActionCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(info.Label));
            Assert.False(string.IsNullOrWhiteSpace(info.Help));
            Assert.All(info.Parameters, p => Assert.False(string.IsNullOrWhiteSpace(p.Description)));
        }

        Assert.Equal(7, ActionCatalog.Grouped.Count());
    }

    [Fact]
    public void Find_returns_the_entry_or_null()
    {
        Assert.Equal("Volumen", ActionCatalog.Find(ActionTypes.AudioVolume)!.Label);
        Assert.Null(ActionCatalog.Find("no.existe"));
    }

    [Fact]
    public void Kind_text_describes_ranges_and_choices_in_spanish()
    {
        Assert.Equal("entero de -100 a 100", ActionCatalog.Find("audio.volume")!.Parameters[0].KindText);
        Assert.Equal("uno de: playpause, next, previous", ActionCatalog.Find("media")!.Parameters[0].KindText);
        Assert.Equal("lista de textos", ActionCatalog.Find("process.run")!.Parameters.First(p => p.Name == "args").KindText);
    }
}

public class AssistantGuideTests
{
    private static readonly string GuidePath = Path.Combine(TestSupport.RepoRoot, "docs", "guia-para-ia.md");

    [Fact]
    public void The_guide_in_the_repository_is_what_the_code_generates()
    {
        var onDisk = File.ReadAllText(GuidePath).ReplaceLineEndings("\n");

        Assert.Equal(AssistantGuide.Build(), onDisk);
    }

    [Fact]
    public void The_guide_has_fewer_than_4000_words()
    {
        var words = AssistantGuide.Build().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

        Assert.InRange(words, 500, 3999);
    }

    [Fact]
    public void The_guide_documents_every_action_with_its_example()
    {
        var guide = AssistantGuide.Build();

        foreach (var info in ActionCatalog.All)
        {
            Assert.Contains($"**`{info.Type}`**", guide);
            Assert.Contains(info.Example, guide);
            foreach (var parameter in info.Parameters)
            {
                Assert.Contains($"`{parameter.Name}`", guide);
            }
        }
    }

    [Fact]
    public void The_guide_states_the_geometry_without_ambiguity()
    {
        var guide = AssistantGuide.Build();

        Assert.Contains("[1,1]  [1,2]  [1,3]  [1,4]  [1,5]", guide);
        Assert.Contains("[2,1]  [2,2]  [2,3]  [2,4]  [2,5]", guide);
        Assert.Contains("\"fila,columna\"", guide);
        Assert.Contains("La fila 1 es la de arriba", guide);
        Assert.Contains("la 1 es la de la izquierda", guide);
        Assert.Contains("La zona N está justo encima de la perilla N", guide);
        Assert.Contains("`strip.zones`", guide);
    }

    [Fact]
    public void The_guide_tells_the_assistant_how_to_answer_and_about_approval()
    {
        var guide = AssistantGuide.Build();

        Assert.Contains("un solo bloque de código", guide);
        Assert.Contains("pregunta antes de responder", guide);
        Assert.Contains("sin aprobar", guide);
        Assert.Contains("`{ \"profiles\": [ ... ] }`", guide);
    }

    [Fact]
    public void The_full_example_is_valid_and_has_no_unknown_fields()
    {
        var node = (JsonObject)JsonNode.Parse(AssistantGuide.FullExample)!;
        var profile = TestSupport.Parse(AssistantGuide.FullExample);

        Assert.Empty(ProfileValidator.Validate(profile));
        Assert.Empty(UnknownFields.Find(node, profile));
        Assert.Equal("reuniones", profile.Id);
        Assert.Equal(2, profile.Pages.Count);
    }

    [Fact]
    public void The_guide_is_generated_from_the_catalog_not_copied()
    {
        // A type that the catalog lists shows up in the guide: the proof that adding one needs no manual text.
        var guide = AssistantGuide.Build();
        Assert.All(ActionTypes.Known.Keys, type => Assert.Contains($"`{type}`", guide));
    }
}

public class AssistantResponseTests
{
    private const string Profile = """{ "schemaVersion": 1, "id": "uno", "name": "Uno", "pages": [ { "id": "p" } ] }""";

    [Fact]
    public void Bare_json_object_is_one_profile()
    {
        var result = AssistantResponse.Extract(Profile);

        Assert.True(result.Success);
        Assert.Equal("uno", result.Profiles.Single()["id"]!.GetValue<string>());
    }

    [Fact]
    public void A_code_block_with_text_around_it_is_read()
    {
        var text = $"¡Claro! Aquí tienes el perfil:\n\n```json\n{Profile}\n```\n\nCuando lo importes tendrás que aprobar los atajos.";

        var result = AssistantResponse.Extract(text);

        Assert.True(result.Success);
        Assert.Single(result.Profiles);
    }

    [Fact]
    public void A_code_block_without_a_language_is_read()
    {
        var result = AssistantResponse.Extract($"```\n{Profile}\n```");

        Assert.True(result.Success);
    }

    [Fact]
    public void With_several_blocks_the_last_valid_one_wins()
    {
        var other = Profile.Replace("\"uno\"", "\"dos\"");
        var text = $"Primera idea:\n```json\n{Profile}\n```\nMejor así:\n```json\n{other}\n```\nY un comando:\n```bash\nren4 import json x\n```";

        var result = AssistantResponse.Extract(text);

        Assert.Equal("dos", result.Profiles.Single()["id"]!.GetValue<string>());
    }

    [Fact]
    public void A_broken_last_block_does_not_hide_an_earlier_valid_one()
    {
        var text = $"```json\n{Profile}\n```\n```json\n{{ \"id\": \n```";

        var result = AssistantResponse.Extract(text);

        Assert.Equal("uno", result.Profiles.Single()["id"]!.GetValue<string>());
    }

    [Fact]
    public void A_list_of_profiles_is_read()
    {
        var result = AssistantResponse.Extract($"[{Profile}, {Profile.Replace("uno", "dos")}]");

        Assert.Equal(["uno", "dos"], result.Profiles.Select(p => p["id"]!.GetValue<string>()));
    }

    [Fact]
    public void The_profiles_wrapper_is_read()
    {
        var wrapped = $"{{ \"profiles\": [ {Profile}, {Profile.Replace("uno", "dos")} ] }}";
        var result = AssistantResponse.Extract($"Listo:\n```json\n{wrapped}\n```");

        Assert.Equal(2, result.Profiles.Count);
    }

    [Fact]
    public void Json_between_text_without_a_code_block_is_found()
    {
        var result = AssistantResponse.Extract($"Este es el perfil: {Profile} ¿Lo ajusto?");

        Assert.True(result.Success);
        Assert.Equal("uno", result.Profiles[0]["id"]!.GetValue<string>());
    }

    [Fact]
    public void Braces_inside_strings_do_not_break_the_search()
    {
        var text = """Mira: { "schemaVersion": 1, "id": "a", "name": "Llaves } raras {", "pages": [ { "id": "p" } ] } fin""";

        var result = AssistantResponse.Extract(text);

        Assert.True(result.Success);
        Assert.Equal("Llaves } raras {", result.Profiles[0]["name"]!.GetValue<string>());
    }

    [Fact]
    public void Comments_and_trailing_commas_are_accepted()
    {
        var text = """
            ```json
            {
              // el perfil
              "id": "uno", "name": "Uno",
              "pages": [ { "id": "p", }, ],
            }
            ```
            """;

        Assert.True(AssistantResponse.Extract(text).Success);
    }

    [Fact]
    public void A_profile_like_block_wins_over_a_later_small_snippet()
    {
        var text = $"```json\n{Profile}\n```\nLa acción sería `{{ \"type\": \"media\" }}`.";

        var result = AssistantResponse.Extract(text);

        Assert.Equal("uno", result.Profiles.Single()["id"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Empty_text_says_there_is_nothing_to_review(string? text)
    {
        var result = AssistantResponse.Extract(text);

        Assert.False(result.Success);
        Assert.Contains("pega la respuesta", result.Error);
    }

    [Theory]
    [InlineData("\ufeff")]
    [InlineData("{\"id\":1,\"id\":2}")]
    public void Empty_bom_and_duplicate_properties_do_not_throw(string text)
    {
        Assert.False(AssistantResponse.Extract(text).Success);
    }

    [Fact]
    public void Text_without_json_gets_a_clear_message()
    {
        var result = AssistantResponse.Extract("Claro, dime qué app usas y te armo el perfil.");

        Assert.False(result.Success);
        Assert.Contains("No encontré JSON", result.Error);
    }

    [Fact]
    public void Broken_json_reports_the_line()
    {
        var result = AssistantResponse.Extract("```json\n{\n  \"id\": \"uno\"\n  \"name\": \"x\"\n}\n```");

        Assert.False(result.Success);
        Assert.Contains("no es válido", result.Error);
        Assert.Contains("línea", result.Error);
    }

    [Fact]
    public void A_shell_block_is_not_reported_as_broken_json()
    {
        var result = AssistantResponse.Extract("```bash\nren4 guide\n```");

        Assert.Contains("No encontré JSON", result.Error);
    }

    [Fact]
    public void A_list_with_a_non_object_is_rejected()
    {
        var result = AssistantResponse.Extract($"[{Profile}, 3]");

        Assert.False(result.Success);
        Assert.Contains("elemento 2", result.Error);
    }

    [Fact]
    public void An_empty_list_is_rejected()
    {
        Assert.Contains("vacía", AssistantResponse.Extract("[]").Error);
    }

    [Fact]
    public void Too_many_profiles_are_rejected()
    {
        var many = "[" + string.Join(",", Enumerable.Repeat(Profile, AssistantResponse.MaxProfiles + 1)) + "]";

        Assert.Contains("demasiados", AssistantResponse.Extract(many).Error);
    }

    [Fact]
    public void An_incomplete_list_does_not_import_the_first_profile()
    {
        Assert.False(AssistantResponse.Extract("[" + Profile + ", {").Success);
    }

    [Fact]
    public void Unbalanced_braces_in_prose_do_not_hang()
    {
        var text = string.Concat(Enumerable.Repeat("{ ", 5000)) + Profile;

        var result = AssistantResponse.Extract(text);

        Assert.False(result.Success);
    }
}

public class UnknownFieldsTests
{
    private static IReadOnlyList<ValidationIssue> Find(string json) =>
        UnknownFields.Find((JsonObject)JsonNode.Parse(json)!, TestSupport.Parse(json));

    [Fact]
    public void A_field_the_model_does_not_have_is_reported_with_its_path()
    {
        var issues = Find("""
            { "schemaVersion": 1, "id": "a", "name": "A", "pages": [ { "id": "p", "keys": { "1,1": { "label": "Hola", "onPress": { "type": "media", "command": "next", "volume": 3 } } } } ] }
            """);

        Assert.Equal(["/pages/0/keys/1,1/label", "/pages/0/keys/1,1/onPress/volume"], issues.Select(i => i.Path).Order(StringComparer.Ordinal));
        Assert.All(issues, i => Assert.Equal(IssueSeverity.Warning, i.Severity));
        Assert.All(issues, i => Assert.Equal(IssueCodes.FieldUnknown, i.Code));
    }

    [Fact]
    public void A_clean_profile_has_nothing_to_report()
    {
        Assert.Empty(Find("""
            { "$schema": "x", "schemaVersion": 1, "id": "a", "name": "A", "variables": { "x": "y" },
              "pages": [ { "id": "p", "keys": { "1,1": { "title": null, "style": { "background": { "from": "#000000", "to": "#FFFFFF" } } } } } ] }
            """));
    }
}

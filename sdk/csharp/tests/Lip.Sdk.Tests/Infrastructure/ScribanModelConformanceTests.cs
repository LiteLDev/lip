using System.Text.Json;
using Lip.Sdk.Internal.Infrastructure;
using Scriban;
using Scriban.Syntax;

namespace Lip.Sdk.Tests.Infrastructure;

/// Scriban templates rendered with the members of a JSON object as their variables, as lip renders
/// those of a tooth.json of format 3 (protocol/lip-compatibility.7.scd, "tooth.json"), verified
/// against tests/sdk/conformance/parse/templates.jsonl: what each template renders to, or the kind of
/// exception that it fails with.
public class ScribanModelConformanceTests {
  [Fact]
  public void Render_EveryFixtureTemplate_RendersAsTheFixtureSays() {
    List<string> failures = [];
    int cases = 0;
    foreach (JsonDocument line in Conformance.JsonLines("parse", "templates.jsonl")) {
      using (line) {
        cases++;
        JsonElement row = line.RootElement;
        string template = row.GetProperty("template").GetString()!;
        string? want = Conformance.StringOrNull(row, "want");
        string? err = Conformance.StringOrNull(row, "err");
        using JsonDocument model = JsonDocument.Parse(row.GetProperty("model").GetString()!);

        string? got = null;
        string? failure = null;
        try {
          got = ScribanModel.From(model.RootElement).Render(Template.Parse(template));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ScriptRuntimeException) {
          failure = ex.GetType().Name;
        }

        if (got != want || failure != err) {
          failures.Add($"{template} with {model.RootElement.GetRawText()}:"
              + (failure is null ? $" rendered '{got}'" : $" failed with {failure}")
              + (err is null ? $", but renders '{want}'" : $", but fails with {err}"));
        }
      }
    }

    Conformance.AssertNone(failures, cases, 100);
  }
}

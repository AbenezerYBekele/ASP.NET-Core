using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;

namespace TaskFlow.Api.Tests;

public sealed class OpenApiTests(TaskFlowApiFactory factory) : IClassFixture<TaskFlowApiFactory>
{
    [Fact]
    public async Task Enums_are_documented_by_name_because_the_api_rejects_integers()
    {
        // The document is only served in Development.
        await using var development = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));

        var document = await development.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var schemas = document.GetProperty("components").GetProperty("schemas");
        Assert.Equal(["Todo", "InProgress", "Done"], EnumNames(schemas.GetProperty("TaskItemStatus")));
        Assert.Equal(["Low", "Medium", "High"], EnumNames(schemas.GetProperty("TaskPriority")));
    }

    private static IEnumerable<string?> EnumNames(JsonElement schema) =>
        schema.GetProperty("enum").EnumerateArray().Select(value => value.GetString());
}

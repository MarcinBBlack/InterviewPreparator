using System.Text.Json.Serialization;

namespace InterviewPreparator.Application.UseCases
{
    public partial class UserSessionHandler
    {
        private sealed record AgentTaskEvaluationResponse(
            [property: JsonPropertyName("message")]
            String Message,
            [property: JsonPropertyName("taskDescription")]
            String TaskDescription,
            [property: JsonPropertyName("evaluation")]
            TaskEvaluationResponse? Evaluation);

    }
}

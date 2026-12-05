using InterviewPreparator.Application.ReadModels;
using System.Text.Json.Serialization;

namespace InterviewPreparator.Application.UseCases
{
    public partial class UserSessionHandler
    {
        private sealed record TaskEvaluationResponse(
            [property: JsonPropertyName("isCompleted")]
            Boolean IsCompleted,
            [property: JsonPropertyName("earnedPoints")]
            Int32 EarnedPoints,
            [property: JsonPropertyName("possiblePoints")]
            Int32 PossiblePoints,
            [property: JsonPropertyName("taskEvaluation")]
            List<TaskEvaluationItem> TaskEvaluationItems);

    }
}

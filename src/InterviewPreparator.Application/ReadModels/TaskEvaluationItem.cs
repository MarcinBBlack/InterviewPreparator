namespace InterviewPreparator.Application.ReadModels;

/// <summary>
/// Represents the evaluation of one error identified in a task response.
/// </summary>
/// <param name="FoundError">Whether the user identified the error.</param>
/// <param name="ProvidedErrorExplanation">Whether the user correctly explained the error.</param>
/// <param name="ProvidedErrorSolution">Whether the user provided a correct solution.</param>
public sealed record TaskEvaluationItem(
    Boolean FoundError,
    Boolean ProvidedErrorExplanation,
    Boolean ProvidedErrorSolution);

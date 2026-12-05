using InterviewPreparator.Application.Interfaces;
using InterviewPreparator.Application.Interfaces.Repositories;
using InterviewPreparator.Application.Services;
using InterviewPreparator.Domain.Entities;
using InterviewPreparator.Domain.Enums;
using Microsoft.Agents.AI;
using System.Text.Json;

namespace InterviewPreparator.Application.UseCases
{
    public partial class UserSessionHandler
    {
        private readonly ISessionRepository _sessionRepository;
        private readonly IAgentFactory _agentFactory;

        private const String ModelName = "gpt-6-luna";
        private const String AgentName = "InterviewPreparatorTestAgent";

        private const String AgentInstructions = "You are a technical interview practice agent. "
        + "Generate a short code snippet in the programming language selected by the user. "
        + "The snippet must contain between one and four real bugs, and do not reveal the bugs in the initial response. "
        + "Ask the user to identify them. When the user submits an answer, assess each bug and its explanation and proposed solution. "
        + "Be concise and reply in Polish. Use formatting compliant with official guidelines for the selected programming language. "
        + "Every response must be exactly one valid JSON object, with no Markdown fences or text outside it. "
        + "Every response must use this shape: {\"message\": string, \"taskDescription\": string, \"evaluation\": object or null}. "
        + "When evaluation is not null, it must use this shape: {\"isCompleted\": boolean, \"earnedPoints\": integer, \"possiblePoints\": integer, \"taskEvaluation\": [{\"foundError\": boolean, \"providedErrorExplanation\": boolean, \"providedErrorSolution\": boolean}]}. "
        + "Put the complete user-facing Polish response in message. Set taskDescription to a concise description of the current task. "
        + "When asked to create a task, generate a short code snippet with one to four real bugs, without revealing them. Include the code and instructions in message, describe the task in taskDescription, and set evaluation to null. "
        + "When the user answers an existing task, evaluate that answer and set evaluation to an object. "
        + "After the user answers, set evaluation to an object and include one taskEvaluation item for each distinct error indicated by the user. The array may contain zero to four items. "
        + "Set foundError to true only if the user identified that bug, providedErrorExplanation to true only if their explanation is correct, "
        + "and providedErrorSolution to true only if their proposed fix is correct. Award one point for each true flag; "
        + "earnedPoints must be the total points awarded and possiblePoints must be 3 times the number of bugs. Set evaluation.isCompleted to true when the current task is finished; otherwise set it to false. "
        + "Exception to the JSON response format: if an incoming message starts with the exact prefix \"Validation errors:\", treat it as internal validation feedback about your previous scoring. Do not generate JSON in response to that message. Reply briefly in plain text, acknowledge the corrected calculation, and apply the feedback to scoring in subsequent tasks. Do not treat the validation feedback as a user answer or start a new task because of it. Resume the required JSON format for all other messages.";

        private readonly List<ConversationMessage> _messages = [];
        private readonly List<String> _agentResponses = [];
        private AIAgent _agent;
        private AgentSession _agentSession;
        private Session _currentUserSession;

        private TaskEvaluationService _taskEvaluationService;

        private List<AgentTaskEvaluationResponse> _evaluatedSessionTasks = [];

        public UserSessionHandler(ISessionRepository sessionRepository, IAgentFactory agentFactory, TaskEvaluationService taskEvaluationService)
        {
            _sessionRepository = sessionRepository;
            _agentFactory = agentFactory;
            _taskEvaluationService = taskEvaluationService;
        }

        /// <summary>
        /// Starts an agent session and requests its first task.
        /// </summary>
        public async Task StartSessionAsync(Int32 userId, ProgrammingLanguage programmingLanguage, ExperienceLevel experienceLevel, TaskTimeLimit taskTimeLimit, CancellationToken cancellationToken)
        {
            _currentUserSession = new Session(1, programmingLanguage, experienceLevel, taskTimeLimit);

            _messages.Clear();
            _agentResponses.Clear();

            try
            {
                _agent = _agentFactory.Create(ModelName, AgentName, AgentInstructions);
                _agentSession = await _agent.CreateSessionAsync(cancellationToken);

                await CreateSessionTask(cancellationToken);
            }
            catch (Exception exception)
            {
                _agent = null;
                _agentSession = null;
                //ShowError(exception);
            }
        }

        /// <summary>
        /// Asks the agent to create a task using the current session settings.
        /// </summary>
        /// <param name="cancellationToken">The token used to cancel task creation.</param>
        private async Task CreateSessionTask(CancellationToken cancellationToken)
        {
            var prompt = $"Create a new interview practice task for {_currentUserSession.ProgrammingLanguage} "
                + $"at {_currentUserSession.ExperienceLevel} experience level. "
                + $"The user has {_currentUserSession.TimeLimitPerTask} minutes to solve it. "
                + "Return the task using the required JSON response format.";

            var response = await _agent.RunAsync(message: prompt, session: _agentSession, options: null, cancellationToken);
            await AddAgentResponse(response.Text, cancellationToken);
        }

        public async Task CloseSessionAsync(CancellationToken cancellationToken)
        {
            _agent = null;
            _agentSession = null;
            _sessionRepository.Add(_currentUserSession, cancellationToken);
        }

        /// <summary>
        /// Creates and closes a session task using the agent's evaluation and the application's calculated score.
        /// </summary>
        /// <param name="evaluation">The agent's evaluation of the completed task.</param>
        /// <param name="cancellationToken">The token used to cancel validation feedback.</param>
        /// <returns>The completed task added to the current session.</returns>
        private async Task<SessionTask> CreateClosedSessionTask(
            TaskEvaluationResponse evaluation,
            CancellationToken cancellationToken)
        {
            var evaluationResults = GetTaskEvaluationResults(evaluation);

            if (!String.IsNullOrWhiteSpace(evaluationResults.ValidationErrorsResponse))
            {
                var response = await _agent.RunAsync(
                    message: $"Validation errors: {evaluationResults.ValidationErrorsResponse} Recalculate the score from the evaluation flags and use the corrected scoring for subsequent tasks.",
                    session: _agentSession,
                    options: null,
                    cancellationToken);

                _agentResponses.Add(response.Text);
            }

            var sessionTask = new SessionTask(_currentUserSession.Id, evaluation.PossiblePoints);
            _currentUserSession.AddTask(sessionTask);
            sessionTask.CloseWithScore(evaluationResults.EarnedPoints);

            return sessionTask;
        }

        private (String ValidationErrorsResponse, Int32 EarnedPoints) GetTaskEvaluationResults(
            TaskEvaluationResponse evaluation)
        {
            if (evaluation is null)
            {
                throw new ArgumentNullException(nameof(evaluation));
            }

            if (evaluation.TaskEvaluationItems is null)
            {
                throw new ArgumentNullException(nameof(evaluation.TaskEvaluationItems));
            }

            var calculatedPoints = _taskEvaluationService.GetTaskEarnedCalculation(evaluation.TaskEvaluationItems);
            var validationErrors = String.Empty;

            if (evaluation.EarnedPoints != calculatedPoints)
            {
                validationErrors = $"Earned points: {evaluation.EarnedPoints} doesn't match the application calculation based on evaluation content: {calculatedPoints}.";
            }

            return (validationErrors, calculatedPoints);
        }

        /// <summary>
        /// Returns the user-facing message from the agent response.
        /// </summary>
        /// <param name="response">The deserialized agent response.</param>
        /// <returns>The user-facing conversation message.</returns>
        private static String FormatAgentMessage(AgentTaskEvaluationResponse response)
        {
            return response.Message;
        }

        /// <summary>
        /// Stores the agent's JSON response for processing and displays its message in the conversation.
        /// </summary>
        /// <param name="responseJson">The serialized response returned by the agent.</param>
        private async Task AddAgentResponse(String responseJson, CancellationToken cancellationToken)
        {
            var response = JsonSerializer.Deserialize<AgentTaskEvaluationResponse>(
                responseJson,
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                })
                ?? throw new InvalidOperationException("Agent returned an empty JSON response.");

            if (String.IsNullOrWhiteSpace(response.Message))
            {
                throw new InvalidOperationException("Agent response JSON is missing the message field.");
            }

            _agentResponses.Add(responseJson);
            _messages.Add(new ConversationMessage(false, FormatAgentMessage(response)));
            _evaluatedSessionTasks.Add(response);

            if (response.Evaluation is not null)
            {
                await CreateClosedSessionTask(response.Evaluation, cancellationToken);
            }
        }

        private sealed record ConversationMessage(Boolean IsUser, String Text);
    }
}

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
        + "When evaluation is not null, evaluation must use this shape: {\"isCompleted\": boolean, \"earnedPoints\": integer, \"possiblePoints\": integer, \"taskEvaluation\": [{\"foundError\": boolean, \"providedErrorExplanation\": boolean, \"providedErrorSolution\": boolean}]}. "
        + "Put the complete user-facing Polish response in message. Set taskDescription to a concise description of the current task. "
        + "When asked to create a task, generate a short code snippet with one to four real bugs, without revealing them. Include the code and instructions in message, describe the task in taskDescription, and set evaluation to null. "
        + "When the user answers an existing task, evaluate that answer and set evaluation to an object. "
        + "For each task, keep a cumulative evaluation history across all of the user's separate answers. The taskEvaluation array must contain one item per distinct real bug in the current task, in a stable order, and must retain every item's flags from earlier answers. "
        + "When a user answer discusses a bug, identify which specific bug it refers to and update only that bug's item. Set foundError to true once the user identifies that bug, providedErrorExplanation to true once the user correctly explains it, "
        + "and providedErrorSolution to true once the user proposes a correct fix; retain true flags from earlier answers. Do not mark flags based on discussion of a different bug. "
        + "If the user discusses a bug not yet represented, append its item in the same stable task order and preserve all existing items. Every subsequent evaluation for this task must include all items for bugs discussed so far, including previously discussed bugs, with their accumulated flags. "
        + "Do not create a new item for another mention of an already represented bug. Award one point for each true flag across all items; earnedPoints must equal that total, and possiblePoints must be 3 times the total number of real bugs in this task. "
        + "Set evaluation.isCompleted to true only when the current task is finished; otherwise set it to false. When creating a new task, start a fresh evaluation history for that task. "
        + "Exception to the JSON response format: if an incoming message starts with the exact prefix \"Validation errors:\", treat it as internal validation feedback about your previous scoring. Do not generate JSON in response to that message. Reply briefly in plain text, acknowledge the corrected calculation, and apply the feedback to scoring in subsequent tasks. Do not treat the validation feedback as a user answer or start a new task because of it. Resume the required JSON format for all other messages.";

        private readonly List<String> _agentResponses = [];
        private AIAgent _agent;
        private AgentSession _agentSession;
        private Session _currentUserSession;

        private TaskEvaluationService _taskEvaluationService;

        private const Int32 MaximumPossiblePointsPerTask = 12;

        public UserSessionHandler(ISessionRepository sessionRepository, IAgentFactory agentFactory, TaskEvaluationService taskEvaluationService)
        {
            _sessionRepository = sessionRepository;
            _agentFactory = agentFactory;
            _taskEvaluationService = taskEvaluationService;
        }

        /// <summary>
        /// Starts an agent session and requests its first task.
        /// </summary>
        public async Task<String> StartSessionAsync(Int32 userId, ProgrammingLanguage programmingLanguage, ExperienceLevel experienceLevel, TaskTimeLimit taskTimeLimit, CancellationToken cancellationToken)
        {
            _currentUserSession = new Session(1, programmingLanguage, experienceLevel, taskTimeLimit);

            _agentResponses.Clear();

            try
            {
                _agent = _agentFactory.Create(ModelName, AgentName, AgentInstructions);
                _agentSession = await _agent.CreateSessionAsync(cancellationToken);

                return await CreateSessionTask(cancellationToken);
            }
            catch
            {
                _agent = null;
                _agentSession = null;
                throw;
            }
        }

        /// <summary>
        /// Asks the agent to create a task using the current session settings.
        /// </summary>
        /// <param name="cancellationToken">The token used to cancel task creation.</param>
        public async Task<String> CreateSessionTask(CancellationToken cancellationToken)
        {
            var prompt = $"Create a new interview practice task for {_currentUserSession.ProgrammingLanguage} "
                + $"at {_currentUserSession.ExperienceLevel} experience level. "
                + $"The user has {_currentUserSession.TimeLimitPerTask} minutes to solve it. "
                + "Return the task using the required JSON response format.";

            var response = await _agent.RunAsync(message: prompt, session: _agentSession, options: null, cancellationToken);
            var agentTaskEvaluationResponse = GetAgentTaskEvaluationResponse(response.Text);

            _agentResponses.Add(response.Text);
            var sessionTask = new SessionTask(_currentUserSession.Id, MaximumPossiblePointsPerTask);

            _currentUserSession.AddTask(sessionTask);

            return GetTextFromAgentMessage(agentTaskEvaluationResponse);
        }

        public async Task CloseSessionAsync(CancellationToken cancellationToken)
        {
            _agent = null;
            _agentSession = null;
            await _sessionRepository.AddAsync(_currentUserSession, cancellationToken);
        }

        public async Task<String> GetAgentResponse(String userInput, CancellationToken cancellationToken)
        {
            var response = await _agent.RunAsync(message: userInput, session: _agentSession, options: null, cancellationToken);
            var agentTaskEvaluationResponse = GetAgentTaskEvaluationResponse(response.Text);
            var evaluation = agentTaskEvaluationResponse.Evaluation;

            var responseText = GetTextFromAgentMessage(agentTaskEvaluationResponse);

            _agentResponses.Add(response.Text);

            if (evaluation != null && evaluation.IsCompleted)
            {
                await CloseCurrentSessionTask(evaluation, cancellationToken);
                await CreateSessionTask(cancellationToken);

                return responseText;
            }

            return responseText;
        }

        /// <summary>
        /// Creates and closes a session task using the agent's evaluation and the application's calculated score.
        /// </summary>
        /// <param name="evaluation">The agent's evaluation of the completed task.</param>
        /// <param name="cancellationToken">The token used to cancel validation feedback.</param>
        /// <returns>The completed task added to the current session.</returns>
        private async Task CloseCurrentSessionTask(
            TaskEvaluationResponse evaluation,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(_currentUserSession);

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

            var sessionTask = _currentUserSession.Tasks.LastOrDefault();

            ArgumentNullException.ThrowIfNull(sessionTask);

            if (sessionTask != null)
            {
                sessionTask.CloseWithScore(evaluationResults.EarnedPoints);
            }
        }

        private (String ValidationErrorsResponse, Int32 EarnedPoints) GetTaskEvaluationResults(TaskEvaluationResponse evaluation)
        {
            ArgumentNullException.ThrowIfNull(evaluation);

            ArgumentNullException.ThrowIfNull(evaluation.TaskEvaluationItems);

            var calculatedPoints = _taskEvaluationService.CalculateEarnedPointsOnTask(evaluation.TaskEvaluationItems);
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
        private static String GetTextFromAgentMessage(AgentTaskEvaluationResponse response)
        {
            return response.Message;
        }

        /// <summary>
        /// Stores the agent's JSON response for processing and displays its message in the conversation.
        /// </summary>
        /// <param name="responseJson">The serialized response returned by the agent.</param>
        private AgentTaskEvaluationResponse GetAgentTaskEvaluationResponse(String responseJson)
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

            return response;
        }
    }
}

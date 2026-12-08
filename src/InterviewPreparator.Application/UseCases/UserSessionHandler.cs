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

        private const String AgentInstructions = "You are a technical interview practice agent. Reply concisely in Polish and format code according to the selected language's official guidelines. "
        + "Each response must be exactly one JSON object, with no Markdown fences or text outside it: "
        + "{\"message\": string, \"taskDescription\": string, \"possiblePoints\": integer, \"evaluation\": null or {\"isCompleted\": boolean, \"earnedPoints\": integer, \"taskEvaluation\": [{\"foundError\": boolean, \"providedErrorExplanation\": boolean, \"providedErrorSolution\": boolean}]}}. "
        + "Put all user-facing text in message and a concise current-task description in taskDescription. "
        + "When asked to create a task, make a short code snippet in the selected language with one to four real bugs. Do not reveal the bugs; give the code and instructions in message, set possiblePoints to three times the number of bugs, and set evaluation to null. "
        + "For an existing task, assess the user's answer using the entire conversation for that task, not only the latest message. Keep exactly one taskEvaluation item for each real bug, ordered by the bug's first appearance in the code. Keep this same order and preserve all true flags across responses; initialize unearned flags to false. Update only the item for the bug the user addressed. Set foundError when they identify it, providedErrorExplanation when they correctly explain it, and providedErrorSolution when they give a correct fix. Do not credit discussion of another bug. "
        + "On every response for the current task, keep possiblePoints at three times the number of bugs. On every evaluation, include every bug's item, including bugs not yet discussed. Award one point per true flag; earnedPoints is the sum of true flags. "
        + "If the user asks to finish or close the task, evaluate all of their earlier answers in this task, preserve the resulting flags, and set isCompleted to true. Otherwise set isCompleted to false unless the task is clearly complete. A new task starts a fresh evaluation. Before starting new task, ask user for permission. "
        + "Exception: if the incoming message starts with the exact prefix \"Validation errors:\", treat it as internal scoring feedback, reply briefly in plain text, correct the calculation, and do not treat it as an answer or start a task. Use the JSON format for all other messages.";

        private readonly List<String> _agentResponses = [];
        private AIAgent _agent;
        private AgentSession _agentSession;
        private Session _currentUserSession;

        private TaskEvaluationService _taskEvaluationService;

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
            var sessionTask = new SessionTask(_currentUserSession.Id, agentTaskEvaluationResponse.PossiblePoints);

            _currentUserSession.AddTask(sessionTask);

            return GetTextFromAgentMessage(agentTaskEvaluationResponse);
        }

        public async Task CloseSessionAsync(CancellationToken cancellationToken)
        {
            _agent = null;
            _agentSession = null;
            await _sessionRepository.Add(_currentUserSession, cancellationToken);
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
                var nextTaskMessage = await CreateSessionTask(cancellationToken);

                return $"{responseText}{Environment.NewLine}{Environment.NewLine}{nextTaskMessage}";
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

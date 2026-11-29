using InterviewPreparator.Application.Interfaces;
using Microsoft.Agents.AI;
using Microsoft.AspNetCore.Components;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InterviewPreparator.Web.Components.Pages;

public partial class Home
{
    #region Fields

    private const String ModelName = "gpt-6-luna";
    private const String AgentName = "InterviewPreparatorTestAgent";
    private const String AgentInstructions = "You are a technical interview practice agent. "
        + "Generate a short code snippet in the programming language selected by the user. "
        + "The snippet must contain between one and four real bugs, and do not reveal the bugs in the initial response. "
        + "Ask the user to identify them. When the user submits an answer, distinguish correctly identified bugs from missed bugs, "
        + "then explain each and show a possible fix. Be concise and reply in Polish."
        + "Use formatting compliant with official guidelines for the selected programming language. "
        + "Every response must be exactly one valid JSON object, with no Markdown fences or text outside it. "
        + "Use this shape: {\"message\": string, \"task\": object or null, \"evaluation\": object or null, \"isComplete\": boolean}. "
        + "Put the complete user-facing Polish response in message, including code formatting when needed. "
        + "On the initial response, task must contain language, code, and timeLimitMinutes, and evaluation must be null. "
        + "After an answer, task must be null and evaluation must contain identifiedBugs and missedBugs arrays; each item should explain the bug and its fix. "
        + "Set isComplete to true only when the current task is finished.";

    private Boolean _isBusy;
    private Boolean _hasError;
    private String _selectedLanguage = "C#";
    private String _selectedTimeLimit = "5";
    private String _userAnswer = String.Empty;
    private String? _status;
    private AIAgent? _agent;
    private AgentSession? _agentSession;
    private readonly List<ConversationMessage> _messages = [];
    private readonly List<String> _agentResponses = [];

    #endregion

    #region Properties

    [Inject]
    private IAgentFactory AgentFactory { get; set; } = default!;

    private Boolean IsSessionActive => _agent is not null && _agentSession is not null;

    #endregion

    #region Methods

    /// <summary>
    /// Starts an agent session and asks the agent to generate the first task.
    /// </summary>
    private async Task StartAgentSessionAsync()
    {
        _isBusy = true;
        _hasError = false;
        _status = null;
        _messages.Clear();
        _agentResponses.Clear();

        try
        {
            _agent = AgentFactory.Create(ModelName, AgentName, AgentInstructions);
            _agentSession = await _agent.CreateSessionAsync();

            var response = await _agent.RunAsync(
                $"Start a new interview practice session. Use {_selectedLanguage}. The user has {_selectedTimeLimit} minutes for each task. Generate the first task now.",
                _agentSession);

            AddAgentResponse(response.Text);
        }
        catch (Exception exception)
        {
            _agent = null;
            _agentSession = null;
            ShowError(exception);
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// Sends the user's answer to the agent and appends its response to the conversation.
    /// </summary>
    private async Task SendAnswerAsync()
    {
        if (!IsSessionActive || String.IsNullOrWhiteSpace(_userAnswer))
        {
            return;
        }

        var answer = _userAnswer.Trim();
        _userAnswer = String.Empty;
        _messages.Add(new ConversationMessage(true, answer));
        _isBusy = true;
        _hasError = false;
        _status = null;

        try
        {
            var response = await _agent!.RunAsync(answer, _agentSession);
            AddAgentResponse(response.Text);
        }
        catch (Exception exception)
        {
            ShowError(exception);
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// Ends the current agent session.
    /// </summary>
    private void EndAgentSession()
    {
        _agent = null;
        _agentSession = null;
        _userAnswer = String.Empty;
        _messages.Add(new ConversationMessage(false, "Sesja została zakończona."));
    }

    /// <summary>
    /// Shows an error returned while communicating with the agent.
    /// </summary>
    /// <param name="exception">The exception to display.</param>
    private void ShowError(Exception exception)
    {
        _hasError = true;
        _status = exception.Message;
    }

    /// <summary>
    /// Stores the agent's JSON response for processing and displays its message in the conversation.
    /// </summary>
    /// <param name="responseJson">The serialized response returned by the agent.</param>
    private void AddAgentResponse(String responseJson)
    {
        var response = JsonSerializer.Deserialize<AgentResponse>(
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
    }

    /// <summary>
    /// Formats the JSON response for display, including code stored in the task object.
    /// </summary>
    /// <param name="response">The deserialized agent response.</param>
    /// <returns>The user-facing conversation message.</returns>
    private static String FormatAgentMessage(AgentResponse response)
    {
        if (response.Task is not { ValueKind: JsonValueKind.Object } task
            || !TryGetStringProperty(task, "code", out var code)
            || String.IsNullOrWhiteSpace(code))
        {
            return response.Message;
        }

        if (response.Message.Contains(code, StringComparison.Ordinal))
        {
            return response.Message;
        }

        var language = TryGetStringProperty(task, "language", out var taskLanguage)
            ? taskLanguage
            : String.Empty;

        var codeHeading = String.IsNullOrWhiteSpace(language) ? "Kod zadania:" : $"Kod zadania ({language}):";

        return $"{response.Message}\n\n{codeHeading}\n{code}";
    }

    /// <summary>
    /// Reads a string property from a JSON object without case sensitivity.
    /// </summary>
    /// <param name="element">The JSON object to inspect.</param>
    /// <param name="propertyName">The property name to find.</param>
    /// <param name="value">The property value when it is a string.</param>
    /// <returns>Whether the property exists and contains a string.</returns>
    private static Boolean TryGetStringProperty(JsonElement element, String propertyName, out String value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (String.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.String)
            {
                value = property.Value.GetString() ?? String.Empty;
                return true;
            }
        }

        value = String.Empty;
        return false;
    }

    #endregion

    private sealed record ConversationMessage(Boolean IsUser, String Text);
    private sealed record AgentResponse(
        [property: JsonPropertyName("message")]
        String Message,
        [property: JsonPropertyName("task")]
        JsonElement? Task,
        [property: JsonPropertyName("evaluation")]
        JsonElement? Evaluation,
        [property: JsonPropertyName("isComplete")]
        Boolean IsComplete);
}

using InterviewPreparator.Application.UseCases;
using InterviewPreparator.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace InterviewPreparator.Web.Components.Pages;

public partial class Home
{
    [Inject]
    private UserSessionHandler UserSessionHandler { get; set; } = null!;

    #region Fields

    private Boolean _isBusy;
    private Boolean _hasError;
    private String _userAnswer = String.Empty;
    private String _status = String.Empty;
    private readonly List<(Boolean IsUser, String Text)> _messages = [];
    private String _selectedLanguage = "C#";
    private String _selectedTimeLimit = "5";

    private Boolean IsSessionActive { get; set; }


    #endregion

    #region Properties


    #endregion

    #region Methods

    /// <summary>
    /// Starts a session using the selected language and task time limit.
    /// </summary>
    private async Task StartAgentSessionAsync()
    {
        if (_isBusy || IsSessionActive)
        {
            return;
        }

        _isBusy = true;
        _hasError = false;
        _status = String.Empty;
        _messages.Clear();

        try
        {
            var programmingLanguage = _selectedLanguage switch
            {
                "C#" => ProgrammingLanguage.CSharp,
                "C++" => ProgrammingLanguage.Cpp,
                "T-SQL" => ProgrammingLanguage.TSql,
                "PL-SQL" => ProgrammingLanguage.PlSql,
                _ => Enum.Parse<ProgrammingLanguage>(_selectedLanguage)
            };
            var taskTimeLimit = Enum.Parse<TaskTimeLimit>(_selectedTimeLimit);

            var initialTaskMessage = await UserSessionHandler.StartSessionAsync(
                1,
                programmingLanguage,
                ExperienceLevel.Beginner,
                taskTimeLimit,
                CancellationToken.None);

            _messages.Add((false, initialTaskMessage));
            IsSessionActive = true;
            _status = "Sesja została rozpoczęta.";
        }
        catch (Exception)
        {
            _hasError = true;
            _status = "Nie udało się rozpocząć sesji.";
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// Ends the active session and persists it.
    /// </summary>
    private async Task EndAgentSession()
    {
        if (_isBusy || !IsSessionActive)
        {
            return;
        }

        _isBusy = true;

        try
        {
            await UserSessionHandler.CloseSessionAsync(CancellationToken.None);
            IsSessionActive = false;
            _status = "Sesja została zakończona.";
        }
        catch (Exception)
        {
            _hasError = true;
            _status = "Nie udało się zakończyć sesji.";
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
        if (_isBusy || String.IsNullOrWhiteSpace(_userAnswer))
        {
            return;
        }

        var userAnswer = _userAnswer.Trim();
        _messages.Add((true, userAnswer));
        _userAnswer = String.Empty;
        _isBusy = true;
        _hasError = false;
        _status = String.Empty;

        try
        {
            var agentResponse = await UserSessionHandler.GetAgentResponse(userAnswer, CancellationToken.None);
            _messages.Add((false, agentResponse));
        }
        catch (Exception)
        {
            _hasError = true;
            _status = "Nie udało się uzyskać odpowiedzi agenta. Spróbuj ponownie.";
        }
        finally
        {
            _isBusy = false;
        }
    }

    #endregion

    
}

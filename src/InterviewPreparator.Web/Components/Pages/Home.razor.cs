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
    

    private Boolean _isBusy;
    private Boolean _hasError;
    private String _selectedLanguage = "C#";
    private String _selectedTimeLimit = "5";


    #endregion

    #region Properties


    #endregion

    #region Methods

    /// <summary>
    /// Sends the user's answer to the agent and appends its response to the conversation.
    /// </summary>
    private async Task SendAnswerAsync()
    {
        
    }

    #endregion

    
}

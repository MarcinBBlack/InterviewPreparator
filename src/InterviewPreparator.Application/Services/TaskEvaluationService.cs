using InterviewPreparator.Application.ReadModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace InterviewPreparator.Application.Services
{
    public class TaskEvaluationService
    {
        public Int32 CalculateEarnedPointsOnTask(List<TaskEvaluationItem> taskEvaluationItems)
        {
            if (taskEvaluationItems == null)
            {
                throw new ArgumentNullException($"{nameof(taskEvaluationItems)} cannot be null");
            }

            var pointsSum = 0;

            foreach (var item in taskEvaluationItems)
            {
                pointsSum += item.FoundError ? 1 : 0;
                pointsSum += item.ProvidedErrorExplanation ? 1 : 0;
                pointsSum += item.ProvidedErrorSolution ? 1 : 0;
            }

            return pointsSum;
        }
    }
}

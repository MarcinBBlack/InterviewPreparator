using InterviewPreparator.Application.Interfaces.Repositories;
using InterviewPreparator.Domain.Entities;
using System.Text.Json;

namespace InterviewPreparator.Infrastructure.Repositories
{
    public class SessionRepositoryFlatFile : ISessionRepository
    {
        public Task Add(Session session, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var stream = new StreamWriter($"session_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.txt");
            JsonSerializer.Serialize(stream.BaseStream, session, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            return Task.CompletedTask;
        }
    }
}

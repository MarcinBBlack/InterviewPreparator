using InterviewPreparator.Application.Interfaces.Repositories;
using InterviewPreparator.Domain.Entities;
using InterviewPreparator.Infrastructure.DatabaseContext;

namespace InterviewPreparator.Infrastructure.Repositories
{
    public class SessionRepository : ISessionRepository
    {
        private readonly ApplicationDbContext applicationDbContext;

        public SessionRepository(ApplicationDbContext applicationDbContext)
        {
            this.applicationDbContext = applicationDbContext;
        }

        public async Task AddAsync(Session session, CancellationToken cancellationToken)
        {
            this.applicationDbContext.Sessions.Add(session);
            await this.applicationDbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

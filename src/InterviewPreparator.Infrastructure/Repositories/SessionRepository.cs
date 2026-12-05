using InterviewPreparator.Application.Interfaces.Repositories;
using InterviewPreparator.Domain.Entities;
using InterviewPreparator.Infrastructure.DatabaseContext;
using System;
using System.Collections.Generic;
using System.Text;

namespace InterviewPreparator.Infrastructure.Repositories
{
    internal class SessionRepository : ISessionRepository
    {
        private readonly ApplicationDbContext applicationDbContext;

        public SessionRepository(ApplicationDbContext applicationDbContext)
        {
            this.applicationDbContext = applicationDbContext;
        }

        public void Add(Session session, CancellationToken cancellationToken)
        {
            this.applicationDbContext.Sessions.Add(session);
            this.applicationDbContext.SaveChangesAsync(cancellationToken);
        }
    }
}

using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Services;

public interface IAppSessionService
{
    User? CurrentUser { get; }
    bool IsAuthenticated { get; }
    void SetCurrentUser(User user);
    void ClearSession();
}

public class AppSessionService : IAppSessionService
{
    public User? CurrentUser { get; private set; }
    public bool IsAuthenticated => CurrentUser != null;

    public AppSessionService()
    {
        // Default session for development / initial launch: Administrator
        CurrentUser = new User
        {
            Id = 1,
            Name = "Administrator",
            Role = UserRole.Admin,
            IsActive = true
        };
    }

    public void SetCurrentUser(User user)
    {
        CurrentUser = user;
    }

    public void ClearSession()
    {
        CurrentUser = null;
    }
}

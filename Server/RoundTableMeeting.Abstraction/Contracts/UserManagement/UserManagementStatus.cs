namespace RoundTableMeeting.Abstraction.Contracts.UserManagement;

public enum UserManagementStatus
{
    Success,
    ValidationFailed,
    UsernameConflict,
    Unauthenticated,
    Forbidden,
    LastAdminRequired,
    UserNotFound
}

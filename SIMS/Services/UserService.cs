using SIMS.DatabaseContext.Entities;
using SIMS.Interfaces;

namespace SIMS.Services
{
    public class UserService
    {
        private readonly IUserRepository _userRepository;
        public UserService(IUserRepository repository)
        {
            _userRepository = repository;
        }

        public async Task<User?> LoginUserAsync(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return null;

            var user = await _userRepository.GetUserByUsername(username); // case-insensitive, trimmed
            if (user == null) return null;

            var entered = password.Trim();

            // For now passwords are stored in plain text in DB — compare trimmed values.
            // In production, replace with a secure hashed comparison.
            return string.Equals(user.HashPassword?.Trim(), entered, StringComparison.Ordinal) ? user : null;
        }
    }
}

/**
 * Minimum password length, checked in the forms to save a round trip. The API enforces it
 * (`options.Password.RequiredLength` in SecurityConfigurationExtensions.cs); keep both equal.
 */
export const PASSWORD_MIN_LENGTH = 15

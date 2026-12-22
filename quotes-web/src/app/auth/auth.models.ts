/**
 * JSON of POST /api/auth/login. Mirrors Contracts/AuthContracts.cs in quotes-api.
 * The response names are snake_case because the API sends them that way.
 */
export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  access_token: string;
  refresh_token: string;
  /** Lifetime of the access token in seconds. */
  expires_in: number;
}

Daily Learning Report – Thinkschool Program

Piece 1 – Microsoft Entra ID Login next to my own JWT

Start Time: 10:30 AM
Completion Time: 2:55 PM
Tasks Completed: Yes

What I Learned:

I learned how to let Microsoft (Entra ID) handle customer login, so my API does not have to manage their passwords. I registered my API in the Azure portal and got the Tenant ID, Client ID and Audience. In the code I added a second JWT check for Entra with Authority = https://login.microsoftonline.com/{tenant}/v2.0 and ValidAudience = my Client ID, and kept my own JWT for internal users. I used AddPolicyScheme to read the token's issuer ("iss") and send it to the right check. I added 30 tests (88 passed in total) and tested with a real az token: Entra token gave 201, no token and a Graph token gave 401.

Challenges Faced:

At first I did not understand terms like tenant, issuer, audience and selector. My Gmail account had no Azure directory (error AADSTS16000), so I created a free Azure account. After installing the Azure CLI I had to open a new terminal, and az login needed --allow-no-subscriptions. jwt.ms was down, so I decoded the token in PowerShell. The API did not start in Production mode because user-secrets were not loaded, so I ran it with --environment Development.

Piece 2 – Authorization with Policies and a Custom Handler

Start Time: 3:00 PM
Completion Time: 4:10 PM
Tasks Completed: Yes

What I Learned:

Authentication checks who the user is (401), and authorization checks what they are allowed to do (403). I made named policies in Program.cs that check the quotes.write scope, and a custom handler so users can delete only their own quotes. I tested with real tokens and all tests passed.

Challenges Faced:

Entra puts all scopes in one "scp" string, so RequireClaim did not work and I had to split the string. az login used the wrong tenant (AADSTS500011), so I added --tenant. My user-secrets did not load until I ran "dotnet run -- --environment Development".

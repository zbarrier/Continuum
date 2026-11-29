# GetRDone.SharedKernel

The domain concepts that two or more Get-R-Done features share, such as the IDs of users, clients and vendors, which the
Organizations feature registers and the Orders feature refers to.

Keep it small. A type belongs here only when at least two features use it and it means the same thing in each; anything
one feature owns stays in that feature's `.Abstractions` project. This project holds no grains, events, commands or
infrastructure, and references no feature.

| Type | Used by |
|---|---|
| `UserId`, `ClientId`, `VendorId`, `EmailAddress` | Organizations (who a user is and where they belong), Orders (who started, works or is told about an order) |
| `UserRoles` | Organizations (the roles a user is given), Orders (who may do what to an order) |
| `AutomationUser` | Organizations (the Seed Script that registers the demo's organizations and users), Orders (the automations' service accounts) |

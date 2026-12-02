{
  "Routes": [
    {
      "UpstreamPathTemplate": "/health/presence",
      "UpstreamHttpMethod": [
        "GET"
      ],
      "DownstreamPathTemplate": "/health",
      "DownstreamScheme": "http",
      "DownstreamHostAndPorts": [
        {
          "Host": "host.docker.internal",
          "Port": 5001
        }
      ],
      "Priority": 2
    },
    {
      "UpstreamPathTemplate": "/presence/me",
      "UpstreamHttpMethod": [
        "GET"
      ],
      "DownstreamPathTemplate": "/api/presence/me",
      "DownstreamScheme": "http",
      "DownstreamHostAndPorts": [
        {
          "Host": "host.docker.internal",
          "Port": 5001
        }
      ],
      "Priority": 2,
      "AuthenticationOptions": {
        "AuthenticationProviderKeys": [
          "Bearer"
        ],
        "AllowedScopes": [
          "presence.read"
        ]
      },
      "AddHeadersToRequest": {
        "X-UserId": "Claims[sub] > value"
      }
    },
    {
      "UpstreamPathTemplate": "/presence/{userId}",
      "UpstreamHttpMethod": [
        "GET"
      ],
      "DownstreamPathTemplate": "/api/presence/{userId}",
      "DownstreamScheme": "http",
      "DownstreamHostAndPorts": [
        {
          "Host": "host.docker.internal",
          "Port": 5001
        }
      ],
      "Priority": 1,
      "AuthenticationOptions": {
        "AuthenticationProviderKeys": [
          "Bearer"
        ],
        "AllowedScopes": [
          "presence.read"
        ]
      }
    },
    {
      "UpstreamPathTemplate": "/internal/presence/{userId}",
      "UpstreamHttpMethod": [
        "GET"
      ],
      "DownstreamPathTemplate": "/api/internal/presence/{userId}",
      "DownstreamScheme": "http",
      "DownstreamHostAndPorts": [
        {
          "Host": "host.docker.internal",
          "Port": 5001
        }
      ],
      "Priority": 1,
      "AuthenticationOptions": {
        "AuthenticationProviderKeys": [
          "Bearer"
        ],
        "AllowedScopes": []
      },
      "RouteClaimsRequirement": {
        "role": "internal-service"
      },
      "AddHeadersToRequest": {
        "X-Role": "Claims[role] > value"
      }
    }
  ]
}
import { defineConfig, devices } from '@playwright/test'

// Its own database and port, so a run never touches the data you are looking at.
const url = 'https://localhost:7181'
const database = 'Host=localhost;Port=5432;Database=mowared_e2e'

export default defineConfig({
  testDir: 'e2e',
  workers: 1,
  timeout: 120_000, // one test signs in three people, and a small computer is slow
  expect: { timeout: 15_000 }, // the first request to a cold server is slow
  forbidOnly: !!process.env.CI,
  reporter: 'list',
  use: {
    ...devices['Desktop Chrome'],
    // Uses the Chrome you already have. CI installs its own Chromium.
    ...(process.env.CI ? {} : { channel: 'chrome' }),
    baseURL: url, ignoreHTTPSErrors: true, trace: 'retain-on-failure',
  },
  webServer: [{ command: 'node e2e/fake-gemini.mjs', url: 'http://127.0.0.1:7182' }, {
    command: 'dotnet run --no-launch-profile --project ../src/Mowared.Api',
    url: `${url}/health`, ignoreHTTPSErrors: true, timeout: 120_000, reuseExistingServer: !process.env.CI,
    env: {
      Gemini__Endpoint: 'http://127.0.0.1:7182', Gemini__ApiKey: 'not-a-real-key',
      ASPNETCORE_ENVIRONMENT: 'Development', PublicDemo: 'true', ASPNETCORE_URLS: url, SignIn__AttemptsPerMinute: '1000', Gemini__ReadingsPerMinute: '100', Renewals__EveryMinutes: '0',
      ConnectionStrings__Owner: `${database};Username=mowared;Password=mowared_dev`,
      ConnectionStrings__App: `${database};Username=mowared_web;Password=mowared_web_dev`,
    },
  }],
})

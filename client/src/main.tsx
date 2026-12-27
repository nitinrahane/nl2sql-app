import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { ClerkProvider } from '@clerk/react'
import './index.css'
import App from './App.tsx'
import { clerkEnabled, clerkPublishableKey, developmentAuthBypass } from './authMode'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {clerkEnabled ? (
      <ClerkProvider publishableKey={clerkPublishableKey} afterSignOutUrl="/">
        <App />
      </ClerkProvider>
    ) : developmentAuthBypass ? (
      <App />
    ) : (
      <div className="min-h-screen bg-gray-50 flex items-center justify-center p-6">
        <div className="max-w-md bg-white border border-gray-200 rounded-xl p-6 shadow-sm">
          <h1 className="text-lg font-semibold text-gray-900">Clerk is required</h1>
          <p className="text-sm text-gray-600 mt-2">
            Set <code className="font-mono text-xs">VITE_CLERK_PUBLISHABLE_KEY</code> before starting a production UI.
          </p>
        </div>
      </div>
    )}
  </StrictMode>,
)

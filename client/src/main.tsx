import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { ClerkProvider } from '@clerk/react'
import './index.css'
import App from './App.tsx'

const publishableKey = import.meta.env.VITE_CLERK_PUBLISHABLE_KEY

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {publishableKey ? (
      <ClerkProvider publishableKey={publishableKey} afterSignOutUrl="/">
        <App />
      </ClerkProvider>
    ) : (
      <div className="min-h-screen bg-gray-50 flex items-center justify-center p-6">
        <div className="max-w-md bg-white border border-gray-200 rounded-xl p-6 shadow-sm">
          <h1 className="text-lg font-semibold text-gray-900">Clerk is required</h1>
          <p className="text-sm text-gray-600 mt-2">
            Set <code className="font-mono text-xs">VITE_CLERK_PUBLISHABLE_KEY</code> before starting the UI.
            DataLens does not run without authentication.
          </p>
        </div>
      </div>
    )}
  </StrictMode>,
)

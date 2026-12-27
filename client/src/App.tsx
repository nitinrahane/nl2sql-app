import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { BrowserRouter, Routes, Route } from 'react-router-dom';
import { Show, SignIn } from '@clerk/react';
import { Layout } from './components/Layout';
import { HomePage } from './pages/HomePage';
import { ConnectionManager } from './components/ConnectionManager';
import { AuthBridge } from './components/AuthBridge';
import { clerkEnabled } from './authMode';

const queryClient = new QueryClient({
    defaultOptions: {
        queries: {
            retry: 1,
            staleTime: 30_000,
            refetchOnWindowFocus: false,
        },
    },
});

function SignedOutScreen() {
    return (
        <div className="min-h-screen bg-gray-50 flex flex-col items-center justify-center p-6 gap-4">
            <div className="text-center">
                <h1 className="text-2xl font-bold text-gray-900">DataLens AI</h1>
                <p className="text-sm text-gray-500 mt-1">Sign in to query your databases.</p>
            </div>
            <SignIn routing="hash" />
        </div>
    );
}

function AppRoutes() {
    return (
        <QueryClientProvider client={queryClient}>
            <BrowserRouter>
                <Routes>
                    <Route path="/" element={<Layout />}>
                        <Route index element={<HomePage />} />
                        <Route path="settings" element={<ConnectionManager />} />
                    </Route>
                </Routes>
            </BrowserRouter>
        </QueryClientProvider>
    );
}

function App() {
    if (!clerkEnabled) {
        return <AppRoutes />;
    }

    return (
        <AuthBridge>
            <Show when="signed-out">
                <SignedOutScreen />
            </Show>
            <Show when="signed-in">
                <AppRoutes />
            </Show>
        </AuthBridge>
    );
}

export default App;

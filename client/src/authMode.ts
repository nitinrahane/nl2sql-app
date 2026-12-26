export const clerkPublishableKey = import.meta.env.VITE_CLERK_PUBLISHABLE_KEY as string | undefined;
export const clerkEnabled = Boolean(clerkPublishableKey);
export const developmentAuthBypass = import.meta.env.DEV && !clerkEnabled;

import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// The API base URL is read from VITE_API_BASE_URL (see .env.example).
// The dev server runs on Vite's default port, which the API's CORS
// policy allows for local development.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
  },
});

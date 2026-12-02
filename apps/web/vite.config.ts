import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  build: {
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (id.includes('node_modules/react') || id.includes('node_modules/react-dom') || id.includes('node_modules/react-router')) {
            return 'vendor-react';
          }
          if (id.includes('node_modules/lucide-react')) {
            return 'vendor-icons';
          }
          if (
            id.includes('/pages/modules/AccountingPage') ||
            id.includes('/pages/modules/FeesPage') ||
            id.includes('/pages/modules/HrPayrollPage') ||
            id.includes('/pages/modules/FinanceAndReportsPages')
          ) {
            return 'modules-finance';
          }
          if (
            id.includes('/pages/modules/AcademicsPage') ||
            id.includes('/pages/modules/PeoplePage') ||
            id.includes('/pages/modules/AdmissionsPage') ||
            id.includes('/pages/modules/AttendancePage') ||
            id.includes('/pages/modules/ExamsPage') ||
            id.includes('/pages/modules/TimetablePage')
          ) {
            return 'modules-academics';
          }
          if (id.includes('/pages/modules/')) {
            return 'modules-ops';
          }
          return undefined;
        },
      },
    },
  },
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:8080',
        changeOrigin: false,
      },
    },
  },
});

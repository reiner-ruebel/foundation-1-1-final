import { Navigate, Route, Routes } from "react-router-dom";
import { FoundationMetronicDemoPage } from "./demo/FoundationMetronicDemoPage";
import { demoShellConfig } from "./demo/demoConfig";
import { FoundationMetronicShell } from "./shell/FoundationMetronicShell";

export function App() {
  return (
    <Routes>
      <Route element={<FoundationMetronicShell config={demoShellConfig} />}>
        <Route path="/metronic-smoke" element={<FoundationMetronicDemoPage />} />
        <Route path="*" element={<Navigate replace to="/metronic-smoke" />} />
      </Route>
    </Routes>
  );
}

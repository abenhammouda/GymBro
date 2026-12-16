const { getDefaultConfig } = require('expo/metro-config');
const path = require('path');

const projectRoot = __dirname;
const rootDir = path.resolve(projectRoot, '..');

const config = getDefaultConfig(projectRoot);

// Watch both node_modules: frontend-mobile (expo-router) and root (everything else)
config.watchFolders = [rootDir];

// Resolution order: frontend-mobile/node_modules first, then root node_modules
config.resolver.nodeModulesPaths = [
  path.resolve(projectRoot, 'node_modules'),
  path.resolve(rootDir, 'node_modules'),
];

// Redirect expo-router/_ctx to local shim with hardcoded static path
// (process.env.EXPO_ROUTER_APP_ROOT cannot be resolved dynamically by Metro)
config.resolver.resolveRequest = (context, moduleName, platform) => {
  if (moduleName === 'expo-router/_ctx') {
    return {
      filePath: path.join(projectRoot, '_ctx.web.js'),
      type: 'sourceFile',
    };
  }
  return context.resolveRequest(context, moduleName, platform);
};

module.exports = config;

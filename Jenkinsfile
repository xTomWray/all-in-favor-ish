// Every check lives in build/ci.ps1, so a terminal run and a Jenkins run do the same work.
pipeline {
    agent none

    options {
        disableConcurrentBuilds()
        // This counts the time in the queue too, so it only stops a build that hangs. Each stage limits its own work.
        timeout(time: 12, unit: 'HOURS')
        buildDiscarder(logRotator(numToKeepStr: '30', artifactNumToKeepStr: '5'))
    }

    stages {
        stage('Checks') {
            // Side by side, so the fast checks report while the Android lane builds or waits for the virtual phone.
            parallel {
                stage('Fast checks') {
                    agent { label 'windows-build' }
                    steps {
                        // As an option of this stage, the limit would also count the wait for a free executor.
                        timeout(time: 20, unit: 'MINUTES') {
                            powershell './build/ci.ps1 -Suite fast; exit $LASTEXITCODE'
                        }
                    }
                    post {
                        always {
                            // First, because junit stops this block when there is no report, and the logs are needed most then.
                            archiveArtifacts artifacts: 'artifacts/fast/**', allowEmptyArchive: true
                            junit testResults: 'artifacts/fast/*.junit.xml', allowEmptyResults: false
                        }
                    }
                }

                stage('Android') {
                    // Both stages share this agent and its workspace, so the tests get the package that was just built.
                    agent { label 'android-emulator' }
                    stages {
                        stage('Android build') {
                            options { timeout(time: 45, unit: 'MINUTES') }
                            steps {
                                powershell './build/ci.ps1 -Suite android; exit $LASTEXITCODE'
                            }
                            post {
                                always {
                                    archiveArtifacts artifacts: 'artifacts/android/**', allowEmptyArchive: true
                                }
                            }
                        }

                        stage('Android end-to-end') {
                            // The suite may wait 90 minutes for the virtual phone.
                            options { timeout(time: 120, unit: 'MINUTES') }
                            steps {
                                powershell './build/ci.ps1 -Suite e2e -LockMinutes 90 -Package artifacts/android/*-Signed.apk; exit $LASTEXITCODE'
                            }
                            post {
                                always {
                                    // First, because junit stops this block when there is no report, and the logs are needed most then.
                                    archiveArtifacts artifacts: 'artifacts/e2e/**', excludes: '**/*.apk', allowEmptyArchive: true
                                    junit testResults: 'artifacts/e2e/*.junit.xml', allowEmptyResults: false
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
